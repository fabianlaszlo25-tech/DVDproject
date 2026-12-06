using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DVDProject.EditorTools
{
    [InitializeOnLoad]
    public static class Day1ShelfPolishAndBuddhaUpdate
    {
        private const string FlagFilePath = "ProjectSettings/Day1ShelfPolishAndBuddhaV1_Applied.flag";
        private const string ReportFilePath = "Temp/Day1ShelfPolishReport.txt";

        private const string Day1ScenePath = "Assets/Scenes/01Day.unity";
        private const string ArcadeScenePath = "Assets/Scenes/07Arcade.unity";

        private const string BuddhaFbxPath = "Assets/3DAssets/Props/NewProps/Prop_40_Knockoff_Golden_Buddha.fbx";
        private const string PropMaterialsDir = "Assets/3DAssets/Props/NewProps/Materials";
        private const string GrayedOutMaterialPath = "Assets/materials/M_UnboughtGrayedOut.mat";
        private const string DrawnMaterialPath = "Assets/Shaders/DrawnShader.mat";

        private struct Day1PropTarget
        {
            public string BuyableName;
            public string ActiveName;
            public float TargetWorldMaxDim;
            public bool IsPermanent;
            public bool ReplaceWithNewBuddha;

            public Day1PropTarget(string buyable, string active, float targetMaxDim, bool isPermanent, bool replaceWithNewBuddha = false)
            {
                BuyableName = buyable;
                ActiveName = active;
                TargetWorldMaxDim = targetMaxDim;
                IsPermanent = isPermanent;
                ReplaceWithNewBuddha = replaceWithNewBuddha;
            }
        }

        private static readonly Day1PropTarget[] Day1Targets =
        {
            new Day1PropTarget("Cube_Shelf_Upper_1_Buyable", "Cube_Shelf_Upper_1_Active", 0.240f, true),
            new Day1PropTarget("Cube_Shelf_Upper_2_Buyable", "Cube_Shelf_Upper_2_Active", 0.210f, true),
            new Day1PropTarget("Cube_Shelf_Upper_3_Buyable", "Cube_Shelf_Upper_3_Active", 0.220f, true),
            new Day1PropTarget("Cube_Shelf_Upper_4_Buyable", "Cube_Shelf_Upper_4_Active", 0.300f, true),
            new Day1PropTarget("Cube_Shelf_Lower_1_Buyable", "Cube_Shelf_Lower_1_Active", 0.240f, true),
            new Day1PropTarget("LanternV1_Buyable",          "LanternV1_Active",          0.320f, true),
            new Day1PropTarget("Cube_Shelf_11_Buyable",      "Cube_Shelf_11_Active",      0.240f, true),
            new Day1PropTarget("Cube_Shelf_12_Buyable",      "Cube_Shelf_12_Active",      0.180f, true),
            new Day1PropTarget("Cube_Shelf_13_Buyable",      "Cube_Shelf_13_Active",      0.210f, true),
            new Day1PropTarget("Cube_Shelf_14_Buyable",      "Cube_Shelf_14_Active",      0.290f, true),
            new Day1PropTarget("Cube_Shelf_15_Buyable",      "Cube_Shelf_15_Active",      0.280f, true),
            new Day1PropTarget("Cube_Shelf_16_Buyable",      "Cube_Shelf_16_Active",      0.220f, true),
            new Day1PropTarget("Cube_Shelf_17_Buyable",      "Cube_Shelf_17_Active",      0.180f, true),
            new Day1PropTarget("Cube_Shelf_18_Buyable",      "Cube_Shelf_18_Active",      0.240f, true, replaceWithNewBuddha: true),
            new Day1PropTarget("Cube_Shelf_19_Buyable",      "Cube_Shelf_19_Active",      0.260f, true),
            new Day1PropTarget("HighInactive",               "HighActive",                0.240f, false),
            new Day1PropTarget("NicotineInactive",           "NicotineActive",            0.170f, false),
        };

        private static MethodInfo cachedIntersectRayMeshMethod;
        private static bool intersectRayMeshLookedUp = false;

        static Day1ShelfPolishAndBuddhaUpdate()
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

            RunUpdate();
        }

        [MenuItem("Tools/DVDProject/Update Buddha & Match Day1 Shelf Placement To Arcade")]
        public static void RunUpdate()
        {
            var report = new StringBuilder();
            string originalScenePath = SceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(originalScenePath))
            {
                originalScenePath = Day1ScenePath;
            }

            try
            {
                Material drawnMat = AssetDatabase.LoadAssetAtPath<Material>(DrawnMaterialPath);
                Material grayedOutMat = AssetDatabase.LoadAssetAtPath<Material>(GrayedOutMaterialPath);
                Material goldMat = AssetDatabase.LoadAssetAtPath<Material>($"{PropMaterialsDir}/Buddha_KnockoffGold.mat");
                Material woodMat = AssetDatabase.LoadAssetAtPath<Material>($"{PropMaterialsDir}/Buddha_PlinthWood.mat");

                if (drawnMat == null) throw new InvalidOperationException($"Missing DrawnShader.mat at {DrawnMaterialPath}");
                if (grayedOutMat == null) throw new InvalidOperationException($"Missing M_UnboughtGrayedOut.mat at {GrayedOutMaterialPath}");

                var buddhaMatMap = new Dictionary<string, Material>(StringComparer.Ordinal);
                if (goldMat != null) buddhaMatMap["Buddha_KnockoffGold"] = goldMat;
                if (woodMat != null) buddhaMatMap["Buddha_PlinthWood"] = woodMat;

                GameObject buddhaFbx = ReimportAndRemapBuddhaFbx(buddhaMatMap);
                report.AppendLine($"Reimported {BuddhaFbxPath} (mats={buddhaMatMap.Count}).");

                // 1. Update ONLY the Buddha (#40) in 07Arcade, leaving every other item untouched!
                UpdateBuddhaOnlyInArcade(buddhaFbx, buddhaMatMap, drawnMat, grayedOutMat, report);

                // 2. Scale up and flush-ground ALL 17 shelf/table props & consumables in 01Day
                UpdateAllPropsInDay1(buddhaFbx, buddhaMatMap, drawnMat, grayedOutMat, report);

                AssetDatabase.SaveAssets();

                if (!string.IsNullOrEmpty(originalScenePath) && SceneManager.GetActiveScene().path != originalScenePath)
                {
                    EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
                }

                report.AppendLine("STATUS: SUCCESS");
                Debug.Log("[Day1ShelfPolishAndBuddhaUpdate] STATUS: SUCCESS\n" + report);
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

        private static GameObject ReimportAndRemapBuddhaFbx(Dictionary<string, Material> buddhaMatMap)
        {
            AssetDatabase.ImportAsset(BuddhaFbxPath, ImportAssetOptions.ForceSynchronousImport);
            ModelImporter importer = AssetImporter.GetAtPath(BuddhaFbxPath) as ModelImporter;
            if (importer != null)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                foreach (var kvp in buddhaMatMap)
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kvp.Key);
                    importer.AddRemap(id, kvp.Value);
                }
                importer.SaveAndReimport();
            }

            GameObject loaded = AssetDatabase.LoadAssetAtPath<GameObject>(BuddhaFbxPath);
            if (loaded == null) throw new InvalidOperationException($"Failed to load {BuddhaFbxPath}");
            return loaded;
        }

        private static void UpdateBuddhaOnlyInArcade(
            GameObject buddhaFbx,
            Dictionary<string, Material> buddhaMatMap,
            Material drawnMat,
            Material grayedOutMat,
            StringBuilder report)
        {
            Scene scene = EditorSceneManager.OpenScene(ArcadeScenePath, OpenSceneMode.Single);

            ReplaceModelPreservingBounds(
                FindGameObjectInScene(scene, "Cube_Shelf_18_Buyable"),
                buddhaFbx,
                buddhaMatMap,
                drawnMat,
                grayedOutMat,
                isGrayedOut: true,
                report,
                "07Arcade Cube_Shelf_18_Buyable");

            ReplaceModelPreservingBounds(
                FindGameObjectInScene(scene, "Cube_Shelf_18_Active"),
                buddhaFbx,
                buddhaMatMap,
                drawnMat,
                grayedOutMat,
                isGrayedOut: false,
                report,
                "07Arcade Cube_Shelf_18_Active");

            DrawnShaderTool.SetActiveAllSceneObjects();

            GameObject act18 = FindGameObjectInScene(scene, "Cube_Shelf_18_Active");
            if (act18 != null) act18.SetActive(false);
            GameObject buy18 = FindGameObjectInScene(scene, "Cube_Shelf_18_Buyable");
            if (buy18 != null) buy18.SetActive(true);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException($"Failed to save {ArcadeScenePath}");
            }
        }

        private static void ReplaceModelPreservingBounds(
            GameObject targetGo,
            GameObject fbxAsset,
            Dictionary<string, Material> matMap,
            Material drawnMat,
            Material grayedOutMat,
            bool isGrayedOut,
            StringBuilder report,
            string logLabel)
        {
            if (targetGo == null) return;
            bool wasActive = targetGo.activeSelf;
            if (!wasActive) targetGo.SetActive(true);

            Bounds oldB = ComputeCombinedWorldBounds(targetGo);
            float targetMaxDim = Mathf.Max(oldB.size.x, Mathf.Max(oldB.size.y, oldB.size.z));
            if (targetMaxDim < 0.05f) targetMaxDim = 0.21f;

            Transform oldModel = targetGo.transform.Find("Model");
            Quaternion oldModelLocalRot = oldModel != null ? oldModel.localRotation : Quaternion.identity;
            if (oldModel != null) UnityEngine.Object.DestroyImmediate(oldModel.gameObject);

            GameObject newModel = PrefabUtility.InstantiatePrefab(fbxAsset, targetGo.transform) as GameObject;
            if (newModel == null) throw new InvalidOperationException($"Failed instantiate Buddha on {targetGo.name}");
            newModel.name = "Model";
            newModel.transform.localPosition = Vector3.zero;
            newModel.transform.localRotation = oldModelLocalRot;

            Vector3 pLossy = targetGo.transform.lossyScale;
            float invX = Mathf.Abs(pLossy.x) > 1e-5f ? 1f / pLossy.x : 1f;
            float invY = Mathf.Abs(pLossy.y) > 1e-5f ? 1f / pLossy.y : 1f;
            float invZ = Mathf.Abs(pLossy.z) > 1e-5f ? 1f / pLossy.z : 1f;

            newModel.transform.localScale = new Vector3(invX, invY, invZ);
            Bounds rawB = ComputeCombinedWorldBounds(newModel);
            float rawMax = Mathf.Max(rawB.size.x, Mathf.Max(rawB.size.y, rawB.size.z));
            float worldScale = rawMax > 1e-5f ? (targetMaxDim / rawMax) : 1f;
            newModel.transform.localScale = new Vector3(worldScale * invX, worldScale * invY, worldScale * invZ);

            Bounds placedB = ComputeCombinedWorldBounds(newModel);
            newModel.transform.position += new Vector3(
                oldB.center.x - placedB.center.x,
                oldB.min.y - placedB.min.y,
                oldB.center.z - placedB.center.z);

            if (isGrayedOut)
                ApplyGrayedOutAndDrawnShader(newModel, grayedOutMat, drawnMat);
            else
                ApplyColorMaterialsAndDrawnShader(newModel, matMap, drawnMat);

            RefitBoxCollider(targetGo, newModel, invX, invY, invZ);

            targetGo.SetActive(wasActive);
            EditorUtility.SetDirty(targetGo);
            Bounds verifyB = ComputeCombinedWorldBounds(newModel);
            report.AppendLine($"{logLabel}: preserved minY={verifyB.min.y:F4}, size={verifyB.size:F3}");
        }

        private static void UpdateAllPropsInDay1(
            GameObject buddhaFbx,
            Dictionary<string, Material> buddhaMatMap,
            Material drawnMat,
            Material grayedOutMat,
            StringBuilder report)
        {
            Scene scene = EditorSceneManager.OpenScene(Day1ScenePath, OpenSceneMode.Single);

            GameObject pbo = FindGameObjectInScene(scene, "permanentBoosterObjects");
            GameObject bo = FindGameObjectInScene(scene, "BoosterObjects");
            GameObject inter = FindGameObjectInScene(scene, "interactables");
            Transform[] excludedRoots = {
                pbo != null ? pbo.transform : null,
                bo != null ? bo.transform : null,
                inter != null ? inter.transform : null,
            };

            foreach (Day1PropTarget target in Day1Targets)
            {
                GameObject buyGo = FindGameObjectInScene(scene, target.BuyableName);
                GameObject actGo = FindGameObjectInScene(scene, target.ActiveName);
                if (buyGo == null && actGo == null)
                {
                    report.AppendLine($"01Day WARN: Missing pair {target.BuyableName}/{target.ActiveName}");
                    continue;
                }

                GameObject refGo = buyGo != null ? buyGo : actGo;
                bool refWasAct = refGo.activeSelf;
                refGo.SetActive(true);
                Bounds refBounds = ComputeCombinedWorldBounds(refGo);
                refGo.SetActive(refWasAct);

                float cx = refBounds.center.x;
                float cz = refBounds.center.z;
                float curMinY = refBounds.min.y;

                // Measure exact supporting shelf/table top surface directly below (cx, cz)
                float surfaceY = DetectSurfaceYBelow(scene, excludedRoots, cx, cz, curMinY, out string hitObjName);

                for (int k = 0; k < 2; k++)
                {
                    GameObject go = k == 0 ? buyGo : actGo;
                    if (go == null) continue;
                    bool isBuyable = (k == 0);
                    bool wasAct = go.activeSelf;
                    go.SetActive(true);

                    Transform modelTr = go.transform.Find("Model");
                    if (target.ReplaceWithNewBuddha)
                    {
                        Quaternion oldRot = modelTr != null ? modelTr.localRotation : Quaternion.identity;
                        if (modelTr != null) UnityEngine.Object.DestroyImmediate(modelTr.gameObject);
                        GameObject newB = PrefabUtility.InstantiatePrefab(buddhaFbx, go.transform) as GameObject;
                        newB.name = "Model";
                        newB.transform.localPosition = Vector3.zero;
                        newB.transform.localRotation = oldRot;
                        modelTr = newB.transform;
                    }

                    if (modelTr == null)
                    {
                        report.AppendLine($"01Day WARN: 'Model' child missing on {go.name}");
                        go.SetActive(wasAct);
                        continue;
                    }

                    GameObject modelGo = modelTr.gameObject;
                    Vector3 pLossy = go.transform.lossyScale;
                    float invX = Mathf.Abs(pLossy.x) > 1e-5f ? 1f / pLossy.x : 1f;
                    float invY = Mathf.Abs(pLossy.y) > 1e-5f ? 1f / pLossy.y : 1f;
                    float invZ = Mathf.Abs(pLossy.z) > 1e-5f ? 1f / pLossy.z : 1f;

                    modelGo.transform.localScale = new Vector3(invX, invY, invZ);
                    Bounds unitB = ComputeCombinedWorldBounds(modelGo);
                    float unitMax = Mathf.Max(unitB.size.x, Mathf.Max(unitB.size.y, unitB.size.z));
                    float worldScale = unitMax > 1e-5f ? (target.TargetWorldMaxDim / unitMax) : 1f;
                    modelGo.transform.localScale = new Vector3(worldScale * invX, worldScale * invY, worldScale * invZ);

                    Bounds scaledB = ComputeCombinedWorldBounds(modelGo);
                    float targetBottomY = surfaceY + 0.0005f;
                    modelGo.transform.position += new Vector3(
                        cx - scaledB.center.x,
                        targetBottomY - scaledB.min.y,
                        cz - scaledB.center.z);

                    if (target.ReplaceWithNewBuddha)
                    {
                        if (isBuyable && target.IsPermanent)
                            ApplyGrayedOutAndDrawnShader(modelGo, grayedOutMat, drawnMat);
                        else
                            ApplyColorMaterialsAndDrawnShader(modelGo, buddhaMatMap, drawnMat);
                    }
                    else if (isBuyable && target.IsPermanent)
                    {
                        ApplyGrayedOutAndDrawnShader(modelGo, grayedOutMat, drawnMat);
                    }

                    RefitBoxCollider(go, modelGo, invX, invY, invZ);

                    if (k == 0)
                    {
                        Bounds verifyB = ComputeCombinedWorldBounds(modelGo);
                        report.AppendLine(
                            $"01Day {go.name}: surface={surfaceY:F4} ({hitObjName}), finalMinY={verifyB.min.y:F4}, size={verifyB.size:F3}");
                    }

                    go.SetActive(wasAct);
                    EditorUtility.SetDirty(go);
                }
            }

            DrawnShaderTool.SetActiveAllSceneObjects();

            // Re-enforce default Day 1 visibility: all Buyables active, all Actives hidden
            foreach (Day1PropTarget target in Day1Targets)
            {
                GameObject buyGo = FindGameObjectInScene(scene, target.BuyableName);
                GameObject actGo = FindGameObjectInScene(scene, target.ActiveName);
                if (buyGo != null) buyGo.SetActive(true);
                if (actGo != null) actGo.SetActive(false);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException($"Failed to save {Day1ScenePath}");
            }
        }

        private static float DetectSurfaceYBelow(
            Scene scene,
            Transform[] excludedRoots,
            float wx,
            float wz,
            float currentMinY,
            out string hitSourceName)
        {
            // Cast down from slightly above the item's current bottom (so higher shelf planks above this item are skipped!)
            float startY = currentMinY + 0.09f;
            float minAcceptableY = currentMinY - 0.30f;
            Ray downRay = new Ray(new Vector3(wx, startY, wz), Vector3.down);

            float bestY = float.NegativeInfinity;
            hitSourceName = "fallback";

            // 1. Intersect every non-excluded MeshFilter via UnityEditor.HandleUtility.IntersectRayMesh (works even on non-readable meshes!)
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                MeshRenderer[] rends = root.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    MeshRenderer mr = rends[i];
                    if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                    if (IsUnderAny(mr.transform, excludedRoots)) continue;

                    Bounds b = mr.bounds;
                    if (wx < b.min.x - 0.02f || wx > b.max.x + 0.02f || wz < b.min.z - 0.02f || wz > b.max.z + 0.02f) continue;
                    if (b.min.y > startY || b.max.y < minAcceptableY) continue;

                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;

                    if (TryEditorIntersectRayMesh(downRay, mf.sharedMesh, mr.transform.localToWorldMatrix, out RaycastHit mHit))
                    {
                        if (mHit.normal.y > 0.60f && mHit.point.y >= minAcceptableY && mHit.point.y <= startY && mHit.point.y > bestY)
                        {
                            bestY = mHit.point.y;
                            hitSourceName = $"mesh:{mr.gameObject.name}";
                        }
                    }
                }
            }

            // 2. Also check Colliders (e.g. BoxCollider tabletops or shelves without visible MeshFilter)
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Collider[] cols = root.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                {
                    Collider col = cols[i];
                    if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
                    if (IsUnderAny(col.transform, excludedRoots)) continue;

                    if (col.Raycast(downRay, out RaycastHit cHit, 0.39f))
                    {
                        if (cHit.normal.y > 0.60f && cHit.point.y >= minAcceptableY && cHit.point.y <= startY && cHit.point.y > bestY)
                        {
                            bestY = cHit.point.y;
                            hitSourceName = $"col:{col.gameObject.name}";
                        }
                    }
                }
            }

            if (float.IsNegativeInfinity(bestY))
            {
                bestY = currentMinY;
            }
            return bestY;
        }

        private static bool TryEditorIntersectRayMesh(Ray ray, Mesh mesh, Matrix4x4 matrix, out RaycastHit hit)
        {
            hit = default;
            if (!intersectRayMeshLookedUp)
            {
                intersectRayMeshLookedUp = true;
                cachedIntersectRayMeshMethod = typeof(HandleUtility).GetMethod(
                    "IntersectRayMesh",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
                    null,
                    new Type[] { typeof(Ray), typeof(Mesh), typeof(Matrix4x4), typeof(RaycastHit).MakeByRefType() },
                    null);
            }

            if (cachedIntersectRayMeshMethod == null) return false;

            object[] args = new object[] { ray, mesh, matrix, null };
            bool ok = (bool)cachedIntersectRayMeshMethod.Invoke(null, args);
            if (ok) hit = (RaycastHit)args[3];
            return ok;
        }

        private static bool IsUnderAny(Transform t, Transform[] roots)
        {
            if (t == null || roots == null) return false;
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && (t == roots[i] || t.IsChildOf(roots[i]))) return true;
            }
            return false;
        }

        private static void RefitBoxCollider(GameObject targetGo, GameObject modelGo, float invX, float invY, float invZ)
        {
            Bounds worldB = ComputeCombinedWorldBounds(modelGo);
            Bounds localB = TransformWorldBoundsToLocal(targetGo.transform, worldB);
            BoxCollider box = targetGo.GetComponent<BoxCollider>();
            if (box == null)
            {
                foreach (Collider c in targetGo.GetComponents<Collider>())
                {
                    UnityEngine.Object.DestroyImmediate(c);
                }
                box = targetGo.AddComponent<BoxCollider>();
            }
            box.center = localB.center;
            box.size = new Vector3(
                Mathf.Max(localB.size.x * 1.06f, 0.12f * invX),
                Mathf.Max(localB.size.y * 1.06f, 0.12f * invY),
                Mathf.Max(localB.size.z * 1.06f, 0.12f * invZ));
            EditorUtility.SetDirty(box);
        }

        private static void ApplyColorMaterialsAndDrawnShader(
            GameObject modelGo,
            Dictionary<string, Material> matMap,
            Material drawnMat)
        {
            foreach (MeshRenderer mr in modelGo.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] shared = mr.sharedMaterials;
                if (shared == null || shared.Length == 0) continue;

                var mapped = new List<Material>(shared.Length + 1);
                bool hasOpaque = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Material cur = shared[i];
                    if (cur != null && cur.shader != null && cur.shader.name == "Custom/DrawnShader") continue;

                    Material resolved = cur;
                    if (cur != null && matMap.TryGetValue(cur.name, out Material exact))
                    {
                        resolved = exact;
                    }
                    mapped.Add(resolved);
                    if (resolved == null || resolved.renderQueue < 2500) hasOpaque = true;
                }
                if (hasOpaque && drawnMat != null) mapped.Add(drawnMat);
                mr.sharedMaterials = mapped.ToArray();
                EditorUtility.SetDirty(mr);
            }
        }

        private static void ApplyGrayedOutAndDrawnShader(GameObject modelGo, Material grayedOutMat, Material drawnMat)
        {
            foreach (MeshRenderer mr in modelGo.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] shared = mr.sharedMaterials;
                int baseSlots = 0;
                if (shared != null)
                {
                    for (int i = 0; i < shared.Length; i++)
                    {
                        if (shared[i] != null && shared[i].shader != null && shared[i].shader.name == "Custom/DrawnShader")
                            continue;
                        baseSlots++;
                    }
                }
                baseSlots = Mathf.Max(1, baseSlots);
                Material[] mats = drawnMat != null ? new Material[baseSlots + 1] : new Material[baseSlots];
                for (int i = 0; i < baseSlots; i++) mats[i] = grayedOutMat;
                if (drawnMat != null) mats[baseSlots] = drawnMat;
                mr.sharedMaterials = mats;
                EditorUtility.SetDirty(mr);
            }
        }

        private static Bounds TransformWorldBoundsToLocal(Transform space, Bounds worldBounds)
        {
            Vector3 c = worldBounds.center;
            Vector3 e = worldBounds.extents;
            Bounds localB = default;
            bool init = false;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = space.InverseTransformPoint(new Vector3(c.x + e.x * sx, c.y + e.y * sy, c.z + e.z * sz));
                        if (!init) { localB = new Bounds(pt, Vector3.zero); init = true; }
                        else localB.Encapsulate(pt);
                    }
                }
            }
            return localB;
        }

        private static Bounds ComputeCombinedWorldBounds(GameObject go)
        {
            MeshRenderer[] rends = go.GetComponentsInChildren<MeshRenderer>(true);
            Bounds b = default;
            bool init = false;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                Bounds rb = rends[i].bounds;
                if (rb.size.sqrMagnitude <= 1e-8f) continue;
                if (!init) { b = rb; init = true; }
                else b.Encapsulate(rb);
            }
            return init ? b : new Bounds(go.transform.position, new Vector3(0.1f, 0.1f, 0.1f));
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
