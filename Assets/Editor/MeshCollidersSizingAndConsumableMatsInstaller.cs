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
    public static class MeshCollidersSizingAndConsumableMatsInstaller
    {
        private const string FlagFilePath = "ProjectSettings/MeshCollidersSizingAndMatsV1_Applied.flag";
        private const string ReportFilePath = "Temp/MeshCollidersAndPolishReport.txt";

        private static readonly string[] TargetScenePaths =
        {
            "Assets/Scenes/01Day.unity",
            "Assets/Scenes/07Arcade.unity",
        };

        private struct Day1ScaleTarget
        {
            public string BuyableName;
            public string ActiveName;
            public float TargetWorldMaxDim;
            public bool IsPermanent;

            public Day1ScaleTarget(string buyable, string active, float maxDim, bool isPermanent)
            {
                BuyableName = buyable;
                ActiveName = active;
                TargetWorldMaxDim = maxDim;
                IsPermanent = isPermanent;
            }
        }

        private static readonly Day1ScaleTarget[] Day1ScaleTargets =
        {
            new Day1ScaleTarget("Cube_Shelf_Upper_1_Buyable", "Cube_Shelf_Upper_1_Active", 0.295f, true),
            new Day1ScaleTarget("Cube_Shelf_Upper_2_Buyable", "Cube_Shelf_Upper_2_Active", 0.265f, true),
            new Day1ScaleTarget("Cube_Shelf_Upper_3_Buyable", "Cube_Shelf_Upper_3_Active", 0.275f, true),
            new Day1ScaleTarget("Cube_Shelf_Upper_4_Buyable", "Cube_Shelf_Upper_4_Active", 0.360f, true),
            new Day1ScaleTarget("Cube_Shelf_Lower_1_Buyable", "Cube_Shelf_Lower_1_Active", 0.295f, true),
            new Day1ScaleTarget("LanternV1_Buyable",          "LanternV1_Active",          0.370f, true),
            new Day1ScaleTarget("Cube_Shelf_11_Buyable",      "Cube_Shelf_11_Active",      0.300f, true),
            new Day1ScaleTarget("Cube_Shelf_12_Buyable",      "Cube_Shelf_12_Active",      0.235f, true),
            new Day1ScaleTarget("Cube_Shelf_13_Buyable",      "Cube_Shelf_13_Active",      0.265f, true),
            new Day1ScaleTarget("Cube_Shelf_14_Buyable",      "Cube_Shelf_14_Active",      0.340f, true),
            new Day1ScaleTarget("Cube_Shelf_15_Buyable",      "Cube_Shelf_15_Active",      0.330f, true),
            new Day1ScaleTarget("Cube_Shelf_16_Buyable",      "Cube_Shelf_16_Active",      0.270f, true),
            new Day1ScaleTarget("Cube_Shelf_17_Buyable",      "Cube_Shelf_17_Active",      0.225f, true),
            new Day1ScaleTarget("Cube_Shelf_18_Buyable",      "Cube_Shelf_18_Active",      0.295f, true),
            new Day1ScaleTarget("Cube_Shelf_19_Buyable",      "Cube_Shelf_19_Active",      0.310f, true),
            new Day1ScaleTarget("HighInactive",               "HighActive",                0.280f, false),
            new Day1ScaleTarget("NicotineInactive",           "NicotineActive",            0.215f, false),
        };

        static MeshCollidersSizingAndConsumableMatsInstaller()
        {
            EditorApplication.delayCall += TryAutoRunOnce;
        }

        private static void TryAutoRunOnce()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += TryAutoRunOnce;
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(FlagFilePath))
            {
                return;
            }

            string dir = Path.GetDirectoryName(FlagFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(FlagFilePath, DateTime.UtcNow.ToString("O"));

            RunPolish();
        }

        [MenuItem("Tools/DVDProject/Apply Larger Day1 Props, MeshColliders & Consumable LOD Textures")]
        public static void RunPolish()
        {
            var report = new StringBuilder();
            string originalScenePath = SceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(originalScenePath))
            {
                originalScenePath = TargetScenePaths[0];
            }

            try
            {
                // 1. Add MeshColliders to Player & Remote Prefab assets
                int playerPrefabCols = ApplyMeshCollidersToPrefabSet("playerbasic", 11);
                int remotePrefabCols = ApplyMeshCollidersToPrefabSet("remote", 14);
                report.AppendLine($"Prefab MeshColliders added: players={playerPrefabCols}, remotes={remotePrefabCols}.");

                // 2. Process both scenes
                for (int s = 0; s < TargetScenePaths.Length; s++)
                {
                    ProcessScene(TargetScenePaths[s], report);
                }

                WorldSpaceUpgradeMenu.ClearThumbnailCache();
                AssetDatabase.SaveAssets();

                if (!string.IsNullOrEmpty(originalScenePath) && SceneManager.GetActiveScene().path != originalScenePath)
                {
                    EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
                }

                report.AppendLine("STATUS: SUCCESS");
                Debug.Log("[MeshCollidersSizingAndConsumableMatsInstaller] STATUS: SUCCESS\n" + report);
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

        private static int ApplyMeshCollidersToPrefabSet(string kind, int count)
        {
            int total = 0;
            for (int i = 0; i < count; i++)
            {
                string path = kind == "playerbasic"
                    ? (i == 0 ? "Assets/Prefabs/playerbasic.prefab" : $"Assets/Prefabs/playerbasic {i}.prefab")
                    : $"Assets/Prefabs/remote_tier{i}.prefab";

                if (!File.Exists(path)) continue;
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                if (root == null) continue;

                try
                {
                    total += ApplyMeshCollidersOnly(root, skipNonLod0: false, unpackSceneInstance: false);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            return total;
        }

        private static void ProcessScene(string scenePath, StringBuilder report)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            bool isArcade = scene.name.IndexOf("Arcade", StringComparison.OrdinalIgnoreCase) >= 0;

            // A) Scale up Day 1 props slightly larger with non-touching neighbor safety (leaving 07Arcade untouched!)
            if (!isArcade)
            {
                ScaleUpDay1PropsSafely(scene, report);
            }

            // B) Copy ALL LOD materials/textures from BeerActive -> BeerInactive and EnergyActive -> EnergyInactive in BOTH scenes
            CopyConsumableLodTextures(scene, "beerActive", "beerInactive", report);
            CopyConsumableLodTextures(scene, "energyACTIVE", "energyINACTIVE", report);

            // C) Convert ALL requested objects' interaction colliders to exact MeshColliders
            int meshColCount = 0;

            // C.1 Permanent shelf props (*_Buyable and *_Active under permanentBoosterObjects)
            GameObject pbo = FindGameObjectInScene(scene, "permanentBoosterObjects");
            if (pbo != null)
            {
                for (int i = 0; i < pbo.transform.childCount; i++)
                {
                    Transform ch = pbo.transform.GetChild(i);
                    if (ch == null) continue;
                    bool isBook = ch.name.IndexOf("SM_Book", StringComparison.OrdinalIgnoreCase) >= 0;
                    meshColCount += ApplyMeshCollidersOnly(ch.gameObject, skipNonLod0: isBook, unpackSceneInstance: true);
                }
            }

            // C.2 Temporary consumables / drugs (Beer, Energy Drink, High, Nicotine)
            string[] consumableNames =
            {
                "HighInactive", "HighActive",
                "NicotineInactive", "NicotineActive",
                "beerInactive", "beerActive",
                "energyINACTIVE", "energyACTIVE",
            };
            foreach (string cname in consumableNames)
            {
                GameObject cgo = FindGameObjectInScene(scene, cname);
                if (cgo != null)
                {
                    meshColCount += ApplyMeshCollidersOnly(cgo, skipNonLod0: true, unpackSceneInstance: true);
                }
            }

            // C.3 DVD Players (dvdPlayersandsuch + playerbasic 0..10)
            UpgradeManager upgradeManager = FindComponentInScene<UpgradeManager>(scene);
            GameObject dvdPlayersRoot = FindGameObjectInScene(scene, "dvdPlayersandsuch");
            if (dvdPlayersRoot != null)
            {
                for (int i = 0; i < dvdPlayersRoot.transform.childCount; i++)
                {
                    Transform pChild = dvdPlayersRoot.transform.GetChild(i);
                    if (pChild == null) continue;
                    if (pChild.name.IndexOf("playerbasic", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        meshColCount += ApplyMeshCollidersOnly(pChild.gameObject, skipNonLod0: false, unpackSceneInstance: true);
                    }
                }

                // Wire UpgradeTrigger & InteractableObject directly on dvdPlayersandsuch so child MeshColliders trigger it
                if (upgradeManager != null)
                {
                    int playerPathIdx = -1;
                    for (int p = 0; p < upgradeManager.upgradePaths.Count; p++)
                    {
                        if (upgradeManager.upgradePaths[p] != null &&
                            upgradeManager.upgradePaths[p].category == UpgradeCategory.SpeedMultiplier)
                        {
                            playerPathIdx = p;
                            break;
                        }
                    }

                    UpgradeTrigger trig = dvdPlayersRoot.GetComponent<UpgradeTrigger>();
                    if (trig == null) trig = dvdPlayersRoot.AddComponent<UpgradeTrigger>();
                    trig.pathIndex = playerPathIdx >= 0 ? playerPathIdx : 0;
                    trig.useCategoryOverride = true;
                    trig.categoryOverride = UpgradeCategory.SpeedMultiplier;
                    trig.targetMenu = FindComponentInScene<WorldSpaceUpgradeMenu>(scene);
                    trig.enabled = true;
                    EditorUtility.SetDirty(trig);

                    InteractableObject io = dvdPlayersRoot.GetComponent<InteractableObject>();
                    if (io == null) io = dvdPlayersRoot.AddComponent<InteractableObject>();
                    io.hoverText = "DVD Player Upgrades";
                    io.onClick = new UnityEngine.Events.UnityEvent();
                    io.onClick.AddListener(trig.OpenUpgradeMenu);
                    io.enabled = true;
                    EditorUtility.SetDirty(io);
                }

                // Disable legacy box-collider trigger object "dvdplayers"
                GameObject legacyDvdPlayers = FindGameObjectInScene(scene, "dvdplayers");
                if (legacyDvdPlayers != null && legacyDvdPlayers != dvdPlayersRoot)
                {
                    foreach (Collider lc in legacyDvdPlayers.GetComponentsInChildren<Collider>(true))
                    {
                        if (lc != null) lc.enabled = false;
                    }
                    UpgradeTrigger lut = legacyDvdPlayers.GetComponent<UpgradeTrigger>();
                    if (lut != null) lut.enabled = false;
                    InteractableObject lio = legacyDvdPlayers.GetComponent<InteractableObject>();
                    if (lio != null) lio.enabled = false;
                    EditorUtility.SetDirty(legacyDvdPlayers);
                }
            }

            // C.4 TV Remotes (remote + RemoteControlTV 0..13)
            GameObject remoteRoot = FindRemoteRootInScene(scene);
            if (remoteRoot != null)
            {
                // Strip primitive BoxCollider/etc from remoteRoot itself so raycasts hit exact child RemoteControlTV* MeshColliders
                foreach (Collider rc in remoteRoot.GetComponents<Collider>())
                {
                    if (rc != null) UnityEngine.Object.DestroyImmediate(rc);
                }
                for (int i = 0; i < remoteRoot.transform.childCount; i++)
                {
                    Transform rChild = remoteRoot.transform.GetChild(i);
                    if (rChild == null) continue;
                    meshColCount += ApplyMeshCollidersOnly(rChild.gameObject, skipNonLod0: false, unpackSceneInstance: true);
                }
                EditorUtility.SetDirty(remoteRoot);
            }

            // C.5 Towel & Hammer
            GameObject towelGo = FindGameObjectInScene(scene, "towel");
            if (towelGo != null)
            {
                meshColCount += ApplyMeshCollidersOnly(towelGo, skipNonLod0: true, unpackSceneInstance: true);
            }
            GameObject hammerGo = FindGameObjectInScene(scene, "hammer");
            if (hammerGo != null)
            {
                meshColCount += ApplyMeshCollidersOnly(hammerGo, skipNonLod0: true, unpackSceneInstance: true);
            }

            // D) Enforce default active/inactive resting states cleanly
            EnforceRestingSceneVisibility(scene, isArcade, upgradeManager);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException($"Failed to save '{scenePath}'.");
            }

            report.AppendLine($"Scene '{scene.name}': total MeshColliders active across all targets = {meshColCount}.");
        }

        private static void ScaleUpDay1PropsSafely(Scene scene, StringBuilder report)
        {
            var scaledBuyables = new List<(GameObject buy, GameObject act, float targetMaxDim, float restingMinY, Vector3 centerXZ)>();

            // 1. Scale each target up while pinning exact restingMinY (flush on shelf/table) & XZ center
            foreach (Day1ScaleTarget t in Day1ScaleTargets)
            {
                GameObject buyGo = FindGameObjectInScene(scene, t.BuyableName);
                GameObject actGo = FindGameObjectInScene(scene, t.ActiveName);
                if (buyGo == null && actGo == null) continue;

                GameObject refGo = buyGo != null ? buyGo : actGo;
                bool refWasAct = refGo.activeSelf;
                refGo.SetActive(true);
                Bounds refB = ComputeCombinedRendererBounds(refGo);
                refGo.SetActive(refWasAct);

                float cx = refB.center.x;
                float cz = refB.center.z;
                float minY = refB.min.y;

                ApplyWorldSizePreservingFloor(buyGo, actGo, t.TargetWorldMaxDim, cx, cz, minY);
                scaledBuyables.Add((buyGo, actGo, t.TargetWorldMaxDim, minY, new Vector3(cx, minY, cz)));
            }

            // 2. Collect fixed neighbor objects on shelves & coffee table that should never be overlapped
            var fixedNeighbors = new List<GameObject>();
            string[] neighborNames =
            {
                "SM_Book01_Buyable", "SM_Book02_Buyable", "SM_Book03_Buyable", "SM_Book04_Buyable",
                "beerInactive", "energyINACTIVE",
            };
            foreach (string nn in neighborNames)
            {
                GameObject ngo = FindGameObjectInScene(scene, nn);
                if (ngo != null) fixedNeighbors.Add(ngo);
            }

            // 3. Pairwise non-touching AABB safety loop (enforce >= 1.8cm gap cleanly)
            const float minGap = 0.018f;
            int shrinkAdjustments = 0;

            for (int iter = 0; iter < 6; iter++)
            {
                bool anyOverlap = false;
                var currentBounds = new List<Bounds>(scaledBuyables.Count);
                for (int i = 0; i < scaledBuyables.Count; i++)
                {
                    GameObject g = scaledBuyables[i].buy != null ? scaledBuyables[i].buy : scaledBuyables[i].act;
                    bool wa = g.activeSelf;
                    g.SetActive(true);
                    currentBounds.Add(ComputeCombinedRendererBounds(g));
                    g.SetActive(wa);
                }

                // Check scaled pairs against each other
                bool[] needsShrink = new bool[scaledBuyables.Count];
                for (int i = 0; i < scaledBuyables.Count; i++)
                {
                    Bounds a = currentBounds[i];
                    for (int j = i + 1; j < scaledBuyables.Count; j++)
                    {
                        Bounds b = currentBounds[j];
                        if (BoundsCloseInAllAxes(a, b, minGap))
                        {
                            needsShrink[i] = true;
                            needsShrink[j] = true;
                            anyOverlap = true;
                        }
                    }
                    // Also check against fixed neighbors (books, beer, energy drink)
                    for (int n = 0; n < fixedNeighbors.Count; n++)
                    {
                        GameObject ng = fixedNeighbors[n];
                        bool wa = ng.activeSelf;
                        ng.SetActive(true);
                        Bounds nb = ComputeCombinedRendererBounds(ng);
                        ng.SetActive(wa);
                        if (BoundsCloseInAllAxes(a, nb, minGap))
                        {
                            needsShrink[i] = true;
                            anyOverlap = true;
                        }
                    }
                }

                if (!anyOverlap) break;

                for (int i = 0; i < scaledBuyables.Count; i++)
                {
                    if (!needsShrink[i]) continue;
                    var item = scaledBuyables[i];
                    item.targetMaxDim *= 0.94f;
                    scaledBuyables[i] = item;
                    ApplyWorldSizePreservingFloor(
                        item.buy, item.act, item.targetMaxDim,
                        item.centerXZ.x, item.centerXZ.z, item.restingMinY);
                    shrinkAdjustments++;
                }
            }

            for (int i = 0; i < scaledBuyables.Count; i++)
            {
                GameObject g = scaledBuyables[i].buy != null ? scaledBuyables[i].buy : scaledBuyables[i].act;
                bool wa = g.activeSelf;
                g.SetActive(true);
                Bounds fb = ComputeCombinedRendererBounds(g);
                g.SetActive(wa);
                report.AppendLine($"01Day Scaled {g.name}: size={fb.size:F3}, minY={fb.min.y:F4}");
            }
            report.AppendLine($"01Day Prop non-touching safety adjustments applied: {shrinkAdjustments}.");
        }

        private static bool BoundsCloseInAllAxes(Bounds a, Bounds b, float gap)
        {
            return (a.min.x - gap < b.max.x && a.max.x + gap > b.min.x) &&
                   (a.min.y - gap < b.max.y && a.max.y + gap > b.min.y) &&
                   (a.min.z - gap < b.max.z && a.max.z + gap > b.min.z);
        }

        private static void ApplyWorldSizePreservingFloor(
            GameObject buyGo,
            GameObject actGo,
            float targetMaxDim,
            float cx,
            float cz,
            float restingMinY)
        {
            for (int k = 0; k < 2; k++)
            {
                GameObject go = k == 0 ? buyGo : actGo;
                if (go == null) continue;
                bool wa = go.activeSelf;
                go.SetActive(true);

                Transform modelTr = go.transform.Find("Model");
                if (modelTr != null)
                {
                    Vector3 pLossy = go.transform.lossyScale;
                    float invX = Mathf.Abs(pLossy.x) > 1e-5f ? 1f / pLossy.x : 1f;
                    float invY = Mathf.Abs(pLossy.y) > 1e-5f ? 1f / pLossy.y : 1f;
                    float invZ = Mathf.Abs(pLossy.z) > 1e-5f ? 1f / pLossy.z : 1f;

                    modelTr.localScale = new Vector3(invX, invY, invZ);
                    Bounds unitB = ComputeCombinedRendererBounds(modelTr.gameObject);
                    float unitMax = Mathf.Max(unitB.size.x, Mathf.Max(unitB.size.y, unitB.size.z));
                    float worldScale = unitMax > 1e-5f ? (targetMaxDim / unitMax) : 1f;
                    modelTr.localScale = new Vector3(worldScale * invX, worldScale * invY, worldScale * invZ);

                    Bounds sb = ComputeCombinedRendererBounds(modelTr.gameObject);
                    modelTr.position += new Vector3(
                        cx - sb.center.x,
                        restingMinY - sb.min.y,
                        cz - sb.center.z);
                }

                go.SetActive(wa);
                EditorUtility.SetDirty(go);
            }
        }

        private static void CopyConsumableLodTextures(
            Scene scene,
            string activeName,
            string inactiveName,
            StringBuilder report)
        {
            GameObject actGo = FindGameObjectInScene(scene, activeName);
            GameObject inactGo = FindGameObjectInScene(scene, inactiveName);
            if (actGo == null || inactGo == null)
            {
                report.AppendLine($"Scene '{scene.name}' WARN: Could not find pair '{activeName}'/'{inactiveName}'.");
                return;
            }

            if (PrefabUtility.IsPartOfPrefabInstance(actGo))
            {
                PrefabUtility.UnpackPrefabInstance(actGo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }
            if (PrefabUtility.IsPartOfPrefabInstance(inactGo))
            {
                PrefabUtility.UnpackPrefabInstance(inactGo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            MeshRenderer[] actRends = actGo.GetComponentsInChildren<MeshRenderer>(true);
            MeshRenderer[] inactRends = inactGo.GetComponentsInChildren<MeshRenderer>(true);

            // Build lookup maps by LOD tag (_LOD0.._LOD4) and exact child name, plus LOD0 fallback
            var byName = new Dictionary<string, MeshRenderer>(StringComparer.OrdinalIgnoreCase);
            var byLodTag = new Dictionary<string, MeshRenderer>(StringComparer.OrdinalIgnoreCase);
            MeshRenderer fallbackAct = null;

            for (int i = 0; i < actRends.Length; i++)
            {
                MeshRenderer ar = actRends[i];
                if (ar == null || ar.name.StartsWith("Glow_", StringComparison.OrdinalIgnoreCase)) continue;
                if (ar.sharedMaterials == null || ar.sharedMaterials.Length == 0) continue;

                if (fallbackAct == null) fallbackAct = ar;
                string cleanName = ar.gameObject.name;
                if (!byName.ContainsKey(cleanName)) byName[cleanName] = ar;

                string lodTag = ExtractLodTag(cleanName);
                if (!string.IsNullOrEmpty(lodTag) && !byLodTag.ContainsKey(lodTag))
                {
                    byLodTag[lodTag] = ar;
                    if (lodTag == "_LOD0") fallbackAct = ar;
                }
            }

            if (fallbackAct == null)
            {
                report.AppendLine($"Scene '{scene.name}' WARN: No active MeshRenderers found on '{activeName}'.");
                return;
            }

            int copiedLods = 0;
            for (int i = 0; i < inactRends.Length; i++)
            {
                MeshRenderer ir = inactRends[i];
                if (ir == null || ir.name.StartsWith("Glow_", StringComparison.OrdinalIgnoreCase)) continue;

                MeshRenderer src = null;
                if (!byName.TryGetValue(ir.gameObject.name, out src))
                {
                    string lodTag = ExtractLodTag(ir.gameObject.name);
                    if (string.IsNullOrEmpty(lodTag) || !byLodTag.TryGetValue(lodTag, out src))
                    {
                        src = fallbackAct;
                    }
                }

                if (src == null || src.sharedMaterials == null || src.sharedMaterials.Length == 0) continue;

                ir.sharedMaterials = (Material[])src.sharedMaterials.Clone();
                EditorUtility.SetDirty(ir);
                copiedLods++;
            }

            EditorUtility.SetDirty(inactGo);
            string firstMat = fallbackAct.sharedMaterials[0] != null ? fallbackAct.sharedMaterials[0].name : "null";
            report.AppendLine(
                $"Scene '{scene.name}': copied {copiedLods} LOD renderer(s) from '{activeName}' -> '{inactiveName}' (mat0='{firstMat}').");
        }

        private static string ExtractLodTag(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            for (int k = 0; k <= 5; k++)
            {
                string tag = $"_LOD{k}";
                if (name.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0)
                    return tag;
            }
            return null;
        }

        private static int ApplyMeshCollidersOnly(GameObject root, bool skipNonLod0, bool unpackSceneInstance)
        {
            if (root == null) return 0;

            if (unpackSceneInstance && PrefabUtility.IsPartOfPrefabInstance(root))
            {
                PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            // Strip ALL existing colliders (Box, Sphere, Capsule, old MeshColliders) in hierarchy
            Collider[] existingCols = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < existingCols.Length; i++)
            {
                if (existingCols[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(existingCols[i]);
                }
            }

            Rigidbody rb = root.GetComponentInParent<Rigidbody>();
            if (rb == null) rb = root.GetComponentInChildren<Rigidbody>(true);
            bool needConvex = (rb != null && !rb.isKinematic);

            int added = 0;
            MeshFilter[] mfs = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < mfs.Length; i++)
            {
                MeshFilter mf = mfs[i];
                if (mf == null || mf.sharedMesh == null) continue;
                if (mf.gameObject.name.StartsWith("Glow_", StringComparison.OrdinalIgnoreCase)) continue;

                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;

                if (skipNonLod0 && IsLowerLodName(mf.gameObject.name))
                {
                    continue;
                }

                Mesh mesh = mf.sharedMesh;
                if (mesh.vertexCount < 3 || mesh.triangles == null || mesh.triangles.Length < 3) continue;

                MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = needConvex;
                EditorUtility.SetDirty(mc);
                added++;
            }

            EditorUtility.SetDirty(root);
            return added;
        }

        private static bool IsLowerLodName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("_LOD1", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("_LOD2", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("_LOD3", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("_LOD4", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("_LOD5", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void EnforceRestingSceneVisibility(Scene scene, bool isArcade, UpgradeManager upgradeManager)
        {
            // Keep inactive consumables active and active consumables hidden
            string[] inactiveCons = { "HighInactive", "NicotineInactive", "beerInactive", "energyINACTIVE" };
            string[] activeCons = { "HighActive", "NicotineActive", "beerActive", "energyACTIVE" };
            foreach (string s in inactiveCons)
            {
                GameObject g = FindGameObjectInScene(scene, s);
                if (g != null) g.SetActive(true);
            }
            foreach (string s in activeCons)
            {
                GameObject g = FindGameObjectInScene(scene, s);
                if (g != null) g.SetActive(false);
            }

            // Permanent boosters: Buyables active (unless Arcade-excluded), Actives hidden
            GameObject pbo = FindGameObjectInScene(scene, "permanentBoosterObjects");
            if (pbo != null)
            {
                for (int i = 0; i < pbo.transform.childCount; i++)
                {
                    GameObject ch = pbo.transform.GetChild(i).gameObject;
                    if (ch.name.EndsWith("_Active", StringComparison.Ordinal))
                    {
                        ch.SetActive(false);
                    }
                    else if (ch.name.EndsWith("_Buyable", StringComparison.Ordinal))
                    {
                        bool arcadeExcluded = isArcade && (
                            ch.name == "Cube_Shelf_Upper_1_Buyable" ||
                            ch.name == "Cube_Shelf_Upper_3_Buyable" ||
                            ch.name == "Cube_Shelf_Upper_4_Buyable" ||
                            ch.name == "Cube_Shelf_11_Buyable" ||
                            ch.name == "Cube_Shelf_13_Buyable");
                        ch.SetActive(!arcadeExcluded);
                    }
                }
            }

            if (upgradeManager != null && upgradeManager.upgradePaths != null)
            {
                for (int p = 0; p < upgradeManager.upgradePaths.Count; p++)
                {
                    UpgradePath path = upgradeManager.upgradePaths[p];
                    if (path == null || path.tiers == null) continue;
                    if (path.category == UpgradeCategory.SpeedMultiplier || path.category == UpgradeCategory.RemoteUpgrade)
                    {
                        int eq = Mathf.Clamp(path.equippedIndex, 0, Mathf.Max(0, path.tiers.Count - 1));
                        for (int i = 0; i < path.tiers.Count; i++)
                        {
                            if (path.tiers[i]?.worldGameObject != null)
                            {
                                path.tiers[i].worldGameObject.SetActive(i == eq);
                            }
                        }
                    }
                }
            }
        }

        private static Bounds ComputeCombinedRendererBounds(GameObject go)
        {
            MeshRenderer[] rends = go.GetComponentsInChildren<MeshRenderer>(true);
            Bounds b = default;
            bool init = false;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null || !rends[i].enabled) continue;
                Bounds rb = rends[i].bounds;
                if (rb.size.sqrMagnitude <= 1e-8f) continue;
                if (!init) { b = rb; init = true; }
                else b.Encapsulate(rb);
            }
            return init ? b : new Bounds(go.transform.position, new Vector3(0.1f, 0.1f, 0.1f));
        }

        private static GameObject FindRemoteRootInScene(Scene scene)
        {
            GameObject interactables = FindGameObjectInScene(scene, "interactables");
            if (interactables != null)
            {
                Transform r = interactables.transform.Find("remote");
                if (r != null) return r.gameObject;
            }
            return FindGameObjectInScene(scene, "remote");
        }

        private static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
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
