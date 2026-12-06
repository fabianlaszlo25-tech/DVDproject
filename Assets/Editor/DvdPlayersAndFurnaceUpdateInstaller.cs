using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DVDProject.EditorTools
{
    [InitializeOnLoad]
    public static class DvdPlayersAndFurnaceUpdateInstaller
    {
        private const string FlagFilePath = "ProjectSettings/DvdPlayersAndFurnaceV2_Applied.flag";
        private const string ReportFilePath = "Temp/DvdPlayersInstallReport.txt";

        private const string NewPlayersDir = "Assets/3DAssets/DVDPlayer/NewPlayers";
        private const string NewMaterialsDir = "Assets/3DAssets/DVDPlayer/NewPlayers/Materials";
        private const string DrawnMaterialPath = "Assets/Shaders/DrawnShader.mat";

        private static readonly string[] TargetScenePaths =
        {
            "Assets/Scenes/01Day.unity",
            "Assets/Scenes/07Arcade.unity",
        };

        private static readonly string[] PlayerFbxNames =
        {
            "DVD_T0_PonyErik.fbx",
            "DVD_T1_PonyErikHD.fbx",
            "DVD_T2_CanCung3A70.fbx",
            "DVD_T3_LaBigG.fbx",
            "DVD_T4_BaraSonicHX.fbx",
            "DVD_T5_PonyErikMaxHD.fbx",
            "DVD_T6_GrayhoundBuster.fbx",
            "DVD_T7_BaraSonicGoldenII.fbx",
            "DVD_T8_CanCung7hXb4.fbx",
            "DVD_T9_WaterCooledPony.fbx",
            "DVD_T10_GlitchEndgame.fbx",
        };

        private static readonly string[] FrontIndicatorSuffixes =
        {
            "LCDWindow",        // T0
            "DiscTray",         // T1
            "OversizedLEDRing", // T2
            "DiscTray",         // T3
            "SlantedBezel",     // T4
            "AuxBtn_3",         // T5
            "VU_Dial",          // T6
            "JeweledTrayBezel", // T7
            "Readout_L",        // T8
            "DiscTray",         // T9
            "OddScreen_2",      // T10
        };

        private struct MatDef
        {
            public string Name;
            public Color BaseColor;
            public float Metallic;
            public float Smoothness;
            public bool HasEmission;
            public Color EmissionColor;
            public bool IsTransparent;

            public MatDef(
                string name,
                Color baseColor,
                float metallic,
                float smoothness,
                bool hasEmission = false,
                Color emissionColor = default,
                bool isTransparent = false)
            {
                Name = name;
                BaseColor = baseColor;
                Metallic = metallic;
                Smoothness = smoothness;
                HasEmission = hasEmission;
                EmissionColor = emissionColor;
                IsTransparent = isTransparent;
            }
        }

        private static readonly MatDef[] PlayerMaterialDefs =
        {
            new MatDef("BaraSonic_SportBlue",  new Color(0.16f, 0.34f, 0.72f, 1f), 0.30f, 0.72f),
            new MatDef("CanCung_Slate",        new Color(0.24f, 0.27f, 0.32f, 1f), 0.10f, 0.58f),
            new MatDef("Coolant_Neon",         new Color(0.05f, 0.85f, 0.95f, 1f), 0.00f, 0.85f, true, new Color(0.05f, 0.85f, 0.95f, 1f) * 1.6f),
            new MatDef("Cyber_Graphite",       new Color(0.22f, 0.25f, 0.30f, 1f), 0.35f, 0.65f),
            new MatDef("DVD_BrushedSilver",    new Color(0.76f, 0.78f, 0.82f, 1f), 0.36f, 0.68f),
            new MatDef("DVD_ChampagneBrass",   new Color(0.88f, 0.74f, 0.38f, 1f), 0.38f, 0.74f),
            new MatDef("DVD_Chrome",           new Color(0.90f, 0.92f, 0.96f, 1f), 0.38f, 0.84f),
            new MatDef("DVD_Copper",           new Color(0.84f, 0.48f, 0.26f, 1f), 0.38f, 0.72f),
            new MatDef("DVD_DarkPlastic",      new Color(0.18f, 0.18f, 0.21f, 1f), 0.00f, 0.48f),
            new MatDef("DVD_GlassClear",       new Color(0.78f, 0.90f, 0.98f, 0.32f), 0.00f, 0.92f, false, default, true),
            new MatDef("DVD_LCD_Cyan",         new Color(0.08f, 0.85f, 0.72f, 1f), 0.00f, 0.80f, true, new Color(0.08f, 0.85f, 0.72f, 1f) * 1.5f),
            new MatDef("DVD_LED_Blue",         new Color(0.12f, 0.55f, 1.00f, 1f), 0.00f, 0.80f, true, new Color(0.12f, 0.55f, 1.00f, 1f) * 2.0f),
            new MatDef("DVD_LED_Green",        new Color(0.20f, 0.95f, 0.35f, 1f), 0.00f, 0.80f, true, new Color(0.20f, 0.95f, 0.35f, 1f) * 1.8f),
            new MatDef("DVD_LED_Red",          new Color(1.00f, 0.15f, 0.12f, 1f), 0.00f, 0.80f, true, new Color(1.00f, 0.15f, 0.12f, 1f) * 1.8f),
            new MatDef("DVD_OpticalDisc",      new Color(0.72f, 0.80f, 0.96f, 1f), 0.35f, 0.88f),
            new MatDef("DVD_T0_ScuffedBezel",  new Color(0.64f, 0.60f, 0.51f, 1f), 0.00f, 0.40f),
            new MatDef("DVD_T0_YellowedBeige", new Color(0.24f, 0.23f, 0.22f, 1f), 0.00f, 0.44f),
            new MatDef("GlossBlack",           new Color(0.10f, 0.10f, 0.12f, 1f), 0.15f, 0.84f),
            new MatDef("Grayhound_Armor",      new Color(0.30f, 0.35f, 0.30f, 1f), 0.28f, 0.44f),
            new MatDef("LaBigG_Gunmetal",      new Color(0.34f, 0.37f, 0.42f, 1f), 0.36f, 0.66f),
            new MatDef("Port_Gold",            new Color(0.86f, 0.70f, 0.26f, 1f), 0.38f, 0.72f),
            new MatDef("RCA_0",                new Color(0.85f, 0.14f, 0.14f, 1f), 0.00f, 0.58f),
            new MatDef("RCA_1",                new Color(0.92f, 0.92f, 0.92f, 1f), 0.00f, 0.58f),
            new MatDef("RCA_2",                new Color(0.92f, 0.78f, 0.12f, 1f), 0.00f, 0.58f),
            new MatDef("Rubber_Feet",          new Color(0.12f, 0.12f, 0.14f, 1f), 0.00f, 0.22f),
            new MatDef("Ruby_Jewel",           new Color(0.88f, 0.10f, 0.20f, 1f), 0.10f, 0.90f, true, new Color(0.80f, 0.05f, 0.15f, 1f) * 0.8f),
            new MatDef("T10_PlasmaViolet",     new Color(0.75f, 0.18f, 1.00f, 1f), 0.00f, 0.85f, true, new Color(0.75f, 0.18f, 1.00f, 1f) * 2.4f),
            new MatDef("T10_VoidCarbon",       new Color(0.16f, 0.16f, 0.20f, 1f), 0.32f, 0.60f),
            new MatDef("VU_Amber",             new Color(0.95f, 0.72f, 0.25f, 1f), 0.00f, 0.55f, true, new Color(0.95f, 0.65f, 0.15f, 1f) * 1.1f),
        };

        static DvdPlayersAndFurnaceUpdateInstaller()
        {
            EditorApplication.delayCall += TryAutoInstallOnce;
        }

        private static void TryAutoInstallOnce()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += TryAutoInstallOnce;
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(FlagFilePath))
            {
                return;
            }

            string dir = Path.GetDirectoryName(FlagFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(FlagFilePath, DateTime.UtcNow.ToString("O"));

            RunInstall();
        }

        [MenuItem("Tools/DVDProject/Apply Finished DVD Players And Furnace DrawnShader")]
        public static void RunInstall()
        {
            var report = new StringBuilder();
            string originalScenePath = SceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(originalScenePath))
            {
                originalScenePath = "Assets/Scenes/01Day.unity";
            }

            try
            {
                // 1. Create / update 29 clean URP materials
                Dictionary<string, Material> playerMaterials = EnsurePlayerMaterials();
                report.AppendLine($"Created/updated {playerMaterials.Count} URP player materials.");

                // 2. Import and remap all 11 player FBXs
                GameObject[] fbxPrefabs = new GameObject[11];
                for (int i = 0; i < 11; i++)
                {
                    string fbxPath = $"{NewPlayersDir}/{PlayerFbxNames[i]}";
                    if (AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath) == null)
                    {
                        AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceSynchronousImport);
                    }

                    ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                    if (importer == null)
                    {
                        throw new InvalidOperationException($"ModelImporter missing for '{fbxPath}'.");
                    }

                    importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                    foreach (var kvp in playerMaterials)
                    {
                        var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kvp.Key);
                        importer.AddRemap(id, kvp.Value);
                    }
                    importer.SaveAndReimport();

                    fbxPrefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                    if (fbxPrefabs[i] == null)
                    {
                        throw new InvalidOperationException($"Failed to load imported FBX at '{fbxPath}'.");
                    }
                }
                report.AppendLine("Imported and remapped all 11 DVD player FBXs.");

                // 3. Load DrawnShader.mat
                Material drawnMat = AssetDatabase.LoadAssetAtPath<Material>(DrawnMaterialPath);
                if (drawnMat == null)
                {
                    throw new InvalidOperationException($"DrawnShader.mat not found at '{DrawnMaterialPath}'.");
                }

                // 4. Update all 11 player prefabs (Assets/Prefabs/playerbasic.prefab & playerbasic 1..10.prefab)
                GameObject[] playerPrefabs = new GameObject[11];
                for (int i = 0; i < 11; i++)
                {
                    string prefabPath = i == 0 ? "Assets/Prefabs/playerbasic.prefab" : $"Assets/Prefabs/playerbasic {i}.prefab";
                    GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                    if (root == null)
                    {
                        throw new InvalidOperationException($"Failed to load prefab '{prefabPath}'.");
                    }

                    try
                    {
                        root.transform.localPosition = Vector3.zero;
                        root.transform.localRotation = Quaternion.identity;
                        root.transform.localScale = Vector3.one;

                        for (int c = root.transform.childCount - 1; c >= 0; c--)
                        {
                            UnityEngine.Object.DestroyImmediate(root.transform.GetChild(c).gameObject);
                        }

                        GameObject modelGo = PrefabUtility.InstantiatePrefab(fbxPrefabs[i], root.transform) as GameObject;
                        if (modelGo == null)
                        {
                            throw new InvalidOperationException($"Failed to instantiate FBX inside '{prefabPath}'.");
                        }
                        modelGo.name = "Model";

                        OrientAndGroundModel(modelGo, i, out float alignDot, out Bounds groundedBounds);
                        ApplyPlayerMaterialsAndDrawnShader(modelGo, playerMaterials, drawnMat);

                        if (i == 10 && root.GetComponent<GlitchedPlayerAnimator>() == null)
                        {
                            root.AddComponent<GlitchedPlayerAnimator>();
                        }

                        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                        report.AppendLine(
                            $"Prefab T{i:00} ({prefabPath}): frontDot={alignDot:F3}, groundedBounds size={groundedBounds.size:F3}, min.y={groundedBounds.min.y:F4}");
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(root);
                    }

                    playerPrefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                }

                // 5. Update both scenes (01Day.unity and 07Arcade.unity)
                for (int s = 0; s < TargetScenePaths.Length; s++)
                {
                    InstallInScene(TargetScenePaths[s], fbxPrefabs, playerPrefabs, playerMaterials, drawnMat, report);
                }

                WorldSpaceUpgradeMenu.ClearThumbnailCache();
                AssetDatabase.SaveAssets();

                if (!string.IsNullOrEmpty(originalScenePath) && SceneManager.GetActiveScene().path != originalScenePath)
                {
                    EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
                }

                report.AppendLine("STATUS: SUCCESS");
                Debug.Log("[DvdPlayersAndFurnaceUpdateInstaller] STATUS: SUCCESS\n" + report);
            }
            catch (Exception ex)
            {
                report.AppendLine("STATUS: EXCEPTION");
                report.AppendLine(ex.ToString());
                Debug.LogException(ex);
            }
            finally
            {
                string rDir = Path.GetDirectoryName(ReportFilePath);
                if (!string.IsNullOrEmpty(rDir)) Directory.CreateDirectory(rDir);
                File.WriteAllText(ReportFilePath, report.ToString());
            }
        }

        private static Dictionary<string, Material> EnsurePlayerMaterials()
        {
            if (!AssetDatabase.IsValidFolder(NewMaterialsDir))
            {
                Directory.CreateDirectory(NewMaterialsDir);
                AssetDatabase.Refresh();
            }

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            var dict = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (MatDef def in PlayerMaterialDefs)
            {
                string path = $"{NewMaterialsDir}/{def.Name}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(urpLit) { name = def.Name };
                    AssetDatabase.CreateAsset(mat, path);
                }
                else
                {
                    mat.shader = urpLit;
                }

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", def.BaseColor);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", def.BaseColor);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", def.Metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", def.Smoothness);

                if (def.IsTransparent)
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                    if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", 5f);
                    if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", 10f);
                    if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.DisableKeyword("_ALPHATEST_ON");
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = 3000;
                }
                else
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                    if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", 1f);
                    if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", 0f);
                    if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 1f);
                    mat.SetOverrideTag("RenderType", "Opaque");
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = 2000;
                }

                if (def.HasEmission)
                {
                    mat.EnableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", def.EmissionColor);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
                }

                EditorUtility.SetDirty(mat);
                dict[def.Name] = mat;
            }

            AssetDatabase.SaveAssets();
            return dict;
        }

        private static void OrientAndGroundModel(GameObject modelGo, int tierIndex, out float bestDot, out Bounds finalBounds)
        {
            Transform modelTr = modelGo.transform;
            modelTr.localPosition = Vector3.zero;
            modelTr.localRotation = Quaternion.identity;
            modelTr.localScale = Vector3.one;

            string frontSuffix = FrontIndicatorSuffixes[tierIndex];
            MeshRenderer frontMr = FindPartRenderer(modelTr, frontSuffix);
            if (frontMr == null)
            {
                throw new InvalidOperationException($"Front indicator '{frontSuffix}' not found on T{tierIndex:00}.");
            }

            MeshRenderer footMr = FindAnyFootRenderer(modelTr);
            MeshRenderer topMr = FindPartRenderer(modelTr, "TopLouver_1");
            float[] angles = { 0f, 90f, 180f, 270f };
            Quaternion bestRot = Quaternion.identity;
            bestDot = -2f;

            foreach (float rx in angles)
            {
                foreach (float ry in angles)
                {
                    foreach (float rz in angles)
                    {
                        modelTr.localRotation = Quaternion.Euler(rx, ry, rz);
                        Bounds cb = ComputeCombinedWorldBounds(modelGo);

                        // Every DVD player has Width (X) > Depth (Z) > Height (Y)
                        if (cb.size.x <= cb.size.z * 0.99f || cb.size.z <= cb.size.y * 0.99f)
                        {
                            continue;
                        }

                        if (footMr != null && footMr.bounds.center.y >= cb.center.y)
                        {
                            continue;
                        }
                        if (topMr != null && topMr.bounds.center.y <= cb.center.y)
                        {
                            continue;
                        }

                        Vector3 toFront = frontMr.bounds.center - cb.center;
                        toFront.y = 0f;
                        if (toFront.sqrMagnitude < 1e-6f) continue;
                        toFront.Normalize();

                        float dot = Vector3.Dot(toFront, Vector3.forward);
                        if (dot > bestDot)
                        {
                            bestDot = dot;
                            bestRot = modelTr.localRotation;
                        }
                    }
                }
            }

            if (bestDot < 0.50f)
            {
                throw new InvalidOperationException($"Could not orient player T{tierIndex:00}: bestDot={bestDot:F4}");
            }

            modelTr.localRotation = bestRot;
            Bounds aligned = ComputeCombinedWorldBounds(modelGo);
            modelTr.localPosition = new Vector3(-aligned.center.x, -aligned.min.y, -aligned.center.z);
            finalBounds = ComputeCombinedWorldBounds(modelGo);
        }

        private static void ApplyPlayerMaterialsAndDrawnShader(
            GameObject modelGo,
            Dictionary<string, Material> playerMaterials,
            Material drawnMat)
        {
            foreach (MeshRenderer mr in modelGo.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] shared = mr.sharedMaterials;
                if (shared == null || shared.Length == 0) continue;

                var finalList = new List<Material>(shared.Length + 1);
                bool hasOpaque = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Material m = shared[i];
                    if (m == null) continue;
                    if (m.shader != null && m.shader.name == "Custom/DrawnShader") continue;

                    if (playerMaterials.TryGetValue(m.name, out Material mapped))
                    {
                        m = mapped;
                    }

                    finalList.Add(m);
                    if (m.renderQueue < 2500)
                    {
                        hasOpaque = true;
                    }
                }

                if (hasOpaque && drawnMat != null)
                {
                    finalList.Add(drawnMat);
                }

                mr.sharedMaterials = finalList.ToArray();
                EditorUtility.SetDirty(mr);
            }
        }

        private static void InstallInScene(
            string scenePath,
            GameObject[] fbxPrefabs,
            GameObject[] playerPrefabs,
            Dictionary<string, Material> playerMaterials,
            Material drawnMat,
            StringBuilder report)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException($"Failed to open scene '{scenePath}'.");
            }

            // A) Apply DrawnShader to FurnaceModel in this scene (preserving FirePlaceV1 Transform)
            GameObject firePlaceGo = FindGameObjectInScene(scene, "FirePlaceV1");
            int furnaceDrawnAdded = 0;
            if (firePlaceGo != null)
            {
                Transform furnaceModelTr = firePlaceGo.transform.Find("FurnaceModel");
                if (furnaceModelTr != null)
                {
                    foreach (MeshRenderer mr in furnaceModelTr.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (EnsureRendererHasDrawnMaterial(mr, drawnMat))
                        {
                            furnaceDrawnAdded++;
                        }
                    }
                }
            }
            report.AppendLine($"Scene '{scene.name}': applied DrawnShader to {furnaceDrawnAdded} Furnace renderers (FirePlaceV1 transform untouched).");

            // B) Install all 11 DVD Players via UpgradeManager SpeedMultiplier path
            UpgradeManager upgradeManager = UnityEngine.Object.FindAnyObjectByType<UpgradeManager>(FindObjectsInactive.Include);
            if (upgradeManager == null)
            {
                throw new InvalidOperationException($"UpgradeManager not found in '{scenePath}'.");
            }

            UpgradePath playerPath = null;
            for (int p = 0; p < upgradeManager.upgradePaths.Count; p++)
            {
                if (upgradeManager.upgradePaths[p] != null && upgradeManager.upgradePaths[p].category == UpgradeCategory.SpeedMultiplier)
                {
                    playerPath = upgradeManager.upgradePaths[p];
                    break;
                }
            }

            if (playerPath == null || playerPath.tiers == null || playerPath.tiers.Count < 11)
            {
                throw new InvalidOperationException($"SpeedMultiplier path missing or has < 11 tiers in '{scenePath}'.");
            }

            // Determine scene spot X/Z from existing tier 0 or tier 1 (while preserving exact floor Y=0.216f)
            float spotX = scene.name.IndexOf("07Arcade", StringComparison.OrdinalIgnoreCase) >= 0 ? 1.163f : 1.08f;
            float spotZ = -2.822f;
            GameObject existingT1 = playerPath.tiers[1] != null ? playerPath.tiers[1].worldGameObject : null;
            if (existingT1 != null)
            {
                spotX = existingT1.transform.position.x;
                spotZ = existingT1.transform.position.z;
            }
            else if (playerPath.tiers[0] != null && playerPath.tiers[0].worldGameObject != null)
            {
                spotX = playerPath.tiers[0].worldGameObject.transform.position.x;
                spotZ = playerPath.tiers[0].worldGameObject.transform.position.z;
            }

            Vector3 targetPos = new Vector3(spotX, 0.216f, spotZ);
            Quaternion targetRot = Quaternion.Euler(0f, 180f, 0f);
            Vector3 targetScale = Vector3.one * 1.65f;
            int equippedIdx = Mathf.Clamp(playerPath.equippedIndex, 0, 10);

            GameObject dvdPlayersAndSuch = FindGameObjectInScene(scene, "dvdPlayersandsuch");
            Transform worldParent = dvdPlayersAndSuch != null ? dvdPlayersAndSuch.transform : null;

            for (int i = 0; i < 11; i++)
            {
                UpgradeTier tier = playerPath.tiers[i];
                if (tier == null) continue;

                tier.previewPrefab = playerPrefabs[i];
                tier.previewPositionOffset = new Vector3(0f, -150f, 0f);
                tier.previewScale = new Vector3(75f, 75f, 75f);
                tier.previewRotation = Vector3.zero;
                tier.playerMesh1 = null;
                tier.playerMesh2 = null;

                GameObject wgo = tier.worldGameObject;
                if (i == 0)
                {
                    // T0 is an unpacked scene GameObject: keep GameObject & rebuild Model child cleanly
                    if (wgo == null)
                    {
                        wgo = new GameObject("playerbasic");
                        if (worldParent != null) wgo.transform.SetParent(worldParent, false);
                        tier.worldGameObject = wgo;
                    }

                    for (int c = wgo.transform.childCount - 1; c >= 0; c--)
                    {
                        UnityEngine.Object.DestroyImmediate(wgo.transform.GetChild(c).gameObject);
                    }

                    wgo.transform.localRotation = Quaternion.identity;
                    wgo.transform.localScale = Vector3.one;
                    wgo.transform.localPosition = Vector3.zero;

                    GameObject modelGo = PrefabUtility.InstantiatePrefab(fbxPrefabs[0], wgo.transform) as GameObject;
                    modelGo.name = "Model";
                    OrientAndGroundModel(modelGo, 0, out _, out _);
                    ApplyPlayerMaterialsAndDrawnShader(modelGo, playerMaterials, drawnMat);
                }
                else
                {
                    if (wgo == null)
                    {
                        wgo = PrefabUtility.InstantiatePrefab(playerPrefabs[i], worldParent) as GameObject;
                        tier.worldGameObject = wgo;
                    }
                    else if (PrefabUtility.IsPartOfPrefabInstance(wgo))
                    {
                        // Clear stale overrides referencing old Object.001..007 children while preserving BoosterObject component
                        PrefabUtility.SetPropertyModifications(wgo, Array.Empty<PropertyModification>());
                    }

                    wgo.name = $"playerbasic {i}";

                    if (i == 10 && wgo.GetComponent<GlitchedPlayerAnimator>() == null)
                    {
                        wgo.AddComponent<GlitchedPlayerAnimator>();
                    }
                }

                wgo.transform.SetPositionAndRotation(targetPos, targetRot);
                wgo.transform.localScale = targetScale;
                wgo.SetActive(i == equippedIdx);

                if (PrefabUtility.IsPartOfPrefabInstance(wgo))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(wgo);
                }
                EditorUtility.SetDirty(wgo);
            }

            // Update dvdplayers trigger BoxCollider height so taller tiers (T9/T10) are clickable anywhere
            GameObject dvdPlayersStation = FindGameObjectInScene(scene, "dvdplayers");
            if (dvdPlayersStation != null)
            {
                BoxCollider stationCol = dvdPlayersStation.GetComponent<BoxCollider>();
                if (stationCol != null)
                {
                    stationCol.center = new Vector3(0f, 0.11f, 0f);
                    stationCol.size = new Vector3(0.98f, 0.42f, 0.54f);
                    EditorUtility.SetDirty(stationCol);
                }
            }

            EditorUtility.SetDirty(upgradeManager);

            // C) Sync DrawnShader database for this scene and re-enforce player active visibility
            DrawnShaderTool.SetActiveAllSceneObjects();

            for (int i = 0; i < 11; i++)
            {
                if (playerPath.tiers[i] != null && playerPath.tiers[i].worldGameObject != null)
                {
                    playerPath.tiers[i].worldGameObject.SetActive(i == equippedIdx);
                }
            }

            report.AppendLine(
                $"Scene '{scene.name}': updated 11 DVD players at ({spotX:F3}, 0.216, {spotZ:F3}), rotY=180, scale=1.65, equipped=T{equippedIdx:00}, FirePlaceV1 pos={(firePlaceGo != null ? firePlaceGo.transform.localPosition.ToString("F3") : "none")}.");

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException($"Failed to save scene '{scenePath}'.");
            }
        }

        private static bool EnsureRendererHasDrawnMaterial(MeshRenderer mr, Material drawnMat)
        {
            if (mr == null || drawnMat == null) return false;
            Material[] shared = mr.sharedMaterials;
            if (shared == null || shared.Length == 0) return false;

            bool hasOpaque = false;
            for (int i = 0; i < shared.Length; i++)
            {
                Material m = shared[i];
                if (m == null) continue;
                if (m == drawnMat || (m.shader != null && m.shader.name == "Custom/DrawnShader"))
                {
                    return false;
                }
                if (m.renderQueue < 2500)
                {
                    hasOpaque = true;
                }
            }

            if (!hasOpaque) return false;

            Material[] updated = new Material[shared.Length + 1];
            Array.Copy(shared, updated, shared.Length);
            updated[shared.Length] = drawnMat;
            mr.sharedMaterials = updated;
            EditorUtility.SetDirty(mr);
            return true;
        }

        private static MeshRenderer FindPartRenderer(Transform root, string partSuffix)
        {
            foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.name.EndsWith("__" + partSuffix, StringComparison.Ordinal) ||
                    string.Equals(mr.name, partSuffix, StringComparison.Ordinal))
                {
                    return mr;
                }
            }
            return null;
        }

        private static MeshRenderer FindAnyFootRenderer(Transform root)
        {
            MeshRenderer[] all = root.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name.IndexOf("Foot", StringComparison.OrdinalIgnoreCase) >= 0)
                    return all[i];
            }
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name.IndexOf("CopperDampBase", StringComparison.OrdinalIgnoreCase) >= 0)
                    return all[i];
            }
            for (int i = 0; i < all.Length; i++)
            {
                Material[] mats = all[i].sharedMaterials;
                if (mats == null) continue;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] != null && mats[m].name.IndexOf("Rubber_Feet", StringComparison.OrdinalIgnoreCase) >= 0)
                        return all[i];
                }
            }
            return null;
        }

        private static Bounds ComputeCombinedWorldBounds(GameObject go)
        {
            MeshRenderer[] renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                b.Encapsulate(renderers[i].bounds);
            }
            return b;
        }

        private static GameObject FindGameObjectInScene(Scene scene, string targetName)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Transform found = FindTransformRecursive(root.transform, targetName);
                if (found != null) return found.gameObject;
            }
            return null;
        }

        private static Transform FindTransformRecursive(Transform parent, string targetName)
        {
            if (parent.name == targetName) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindTransformRecursive(parent.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
