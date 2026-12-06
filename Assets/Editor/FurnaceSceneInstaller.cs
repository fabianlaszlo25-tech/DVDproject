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
    public static class FurnaceSceneInstaller
    {
        private const string FurnaceFbxPath = "Assets/3DAssets/Furnace/Furnace.fbx";
        private const string MaterialsDir = "Assets/3DAssets/Furnace/Materials";
        private const string ReportFilePath = "Temp/FurnaceInstallReport.txt";

        private static readonly string[] TargetScenePaths =
        {
            "Assets/Scenes/01Day.unity",
            "Assets/Scenes/07Arcade.unity",
        };

        private const float TargetWorldScale = 1.55f;
        private const float EastWallInnerX = 3.9947f;
        private const float NorthWallInnerZ = -0.8311f;
        private const float WallClearance = 0.055f;

        private struct MatSpec
        {
            public string Name;
            public Color BaseColor;
            public float Metallic;
            public float Smoothness;

            public MatSpec(string name, Color baseColor, float metallic, float smoothness)
            {
                Name = name;
                BaseColor = baseColor;
                Metallic = metallic;
                Smoothness = smoothness;
            }
        }

        private static readonly MatSpec[] FurnaceMaterialSpecs =
        {
            new MatSpec("Furnace_CastIron_Untextured", new Color(0.16f, 0.16f, 0.17f, 1f), 0.75f, 0.32f),
            new MatSpec("Furnace_BronzeIron_Untextured", new Color(0.26f, 0.20f, 0.15f, 1f), 0.80f, 0.42f),
            new MatSpec("Furnace_Steel", new Color(0.42f, 0.43f, 0.45f, 1f), 0.85f, 0.50f),
            new MatSpec("Furnace_Brass", new Color(0.68f, 0.53f, 0.24f, 1f), 0.88f, 0.58f),
            new MatSpec("Furnace_Ash", new Color(0.12f, 0.11f, 0.11f, 1f), 0.00f, 0.12f),
        };

        [MenuItem("Tools/DVDProject/Install Edited Furnace In Both Scenes")]
        public static void InstallInBothScenes()
        {
            var report = new StringBuilder();
            string originalScenePath = SceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(originalScenePath))
            {
                originalScenePath = "Assets/Scenes/07Arcade.unity";
            }

            try
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(FurnaceFbxPath) == null)
                {
                    AssetDatabase.ImportAsset(FurnaceFbxPath, ImportAssetOptions.ForceSynchronousImport);
                }

                Dictionary<string, Material> materials = EnsureUrpMaterials();
                RemapFbxMaterials(materials);

                GameObject furnacePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FurnaceFbxPath);
                if (furnacePrefab == null)
                {
                    string err = $"[FurnaceSceneInstaller] Failed to load FBX at '{FurnaceFbxPath}'.";
                    report.AppendLine("STATUS: ERROR");
                    report.AppendLine(err);
                    Debug.LogError(err);
                    return;
                }

                bool allOk = true;
                foreach (string scenePath in TargetScenePaths)
                {
                    if (!InstallInScene(scenePath, furnacePrefab, materials, report))
                    {
                        allOk = false;
                    }
                }

                AssetDatabase.SaveAssets();

                if (!string.IsNullOrEmpty(originalScenePath) && SceneManager.GetActiveScene().path != originalScenePath)
                {
                    EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
                }

                if (allOk)
                {
                    string okMsg = "[FurnaceSceneInstaller] Successfully installed edited Furnace in both 01Day and 07Arcade scenes.";
                    report.AppendLine("STATUS: SUCCESS");
                    report.AppendLine(okMsg);
                    Debug.Log(okMsg);
                }
                else
                {
                    string errMsg = "[FurnaceSceneInstaller] Completed with errors. Check logs above.";
                    report.AppendLine("STATUS: ERROR");
                    report.AppendLine(errMsg);
                    Debug.LogError(errMsg);
                }
            }
            catch (Exception ex)
            {
                report.AppendLine("STATUS: EXCEPTION");
                report.AppendLine(ex.ToString());
                Debug.LogException(ex);
            }
            finally
            {
                string reportDir = Path.GetDirectoryName(ReportFilePath);
                if (!string.IsNullOrEmpty(reportDir))
                {
                    Directory.CreateDirectory(reportDir);
                }
                File.WriteAllText(ReportFilePath, report.ToString());
            }
        }

        private static Dictionary<string, Material> EnsureUrpMaterials()
        {
            if (!AssetDatabase.IsValidFolder(MaterialsDir))
            {
                Directory.CreateDirectory(MaterialsDir);
                AssetDatabase.Refresh();
            }

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                urpLit = Shader.Find("Standard");
                Debug.LogWarning("[FurnaceSceneInstaller] URP/Lit shader not found; falling back to Standard.");
            }

            var result = new Dictionary<string, Material>();
            foreach (MatSpec spec in FurnaceMaterialSpecs)
            {
                string matPath = $"{MaterialsDir}/{spec.Name}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(urpLit) { name = spec.Name };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else
                {
                    mat.shader = urpLit;
                }

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", spec.BaseColor);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", spec.BaseColor);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", spec.Metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", spec.Smoothness);

                EditorUtility.SetDirty(mat);
                result[spec.Name] = mat;
            }

            AssetDatabase.SaveAssets();
            return result;
        }

        private static void RemapFbxMaterials(Dictionary<string, Material> materials)
        {
            ModelImporter importer = AssetImporter.GetAtPath(FurnaceFbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError($"[FurnaceSceneInstaller] ModelImporter not found for '{FurnaceFbxPath}'.");
                return;
            }

            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var kvp in materials)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kvp.Key);
                importer.AddRemap(id, kvp.Value);
            }

            importer.SaveAndReimport();
        }

        private static bool InstallInScene(
            string scenePath,
            GameObject furnacePrefab,
            Dictionary<string, Material> materials,
            StringBuilder report)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                string err = $"[FurnaceSceneInstaller] Could not open scene '{scenePath}'.";
                report.AppendLine(err);
                Debug.LogError(err);
                return false;
            }

            GameObject firePlaceGo = FindGameObjectInScene(scene, "FirePlaceV1");
            if (firePlaceGo == null)
            {
                string err = $"[FurnaceSceneInstaller] 'FirePlaceV1' not found in '{scenePath}'.";
                report.AppendLine(err);
                Debug.LogError(err);
                return false;
            }

            Transform fpTr = firePlaceGo.transform;

            // Remove old medieval fireplace stone meshes and any prior FurnaceModel (idempotent)
            DestroyChildIfExists(fpTr, "Cube");
            DestroyChildIfExists(fpTr, "Cube.002");
            DestroyChildIfExists(fpTr, "FurnaceModel");

            // Find the preserved fire meshes and fire VFX
            Transform logsTr = fpTr.Find("Cube.018");
            Transform embersPlaneTr = fpTr.Find("Plane");
            Transform vfxTr = fpTr.Find("VFX_Fire_Floor_02_Simple");

            if (logsTr == null || embersPlaneTr == null || vfxTr == null)
            {
                string err = $"[FurnaceSceneInstaller] Missing preserved fire child in '{scenePath}': Cube.018={logsTr != null}, Plane={embersPlaneTr != null}, VFX={vfxTr != null}";
                report.AppendLine(err);
                Debug.LogError(err);
                return false;
            }

            // Instantiate new Furnace under FirePlaceV1
            GameObject furnaceGo = PrefabUtility.InstantiatePrefab(furnacePrefab, fpTr) as GameObject;
            if (furnaceGo == null)
            {
                string err = $"[FurnaceSceneInstaller] Failed to instantiate Furnace prefab in '{scenePath}'.";
                report.AppendLine(err);
                Debug.LogError(err);
                return false;
            }
            furnaceGo.name = "FurnaceModel";
            SetLayerRecursively(furnaceGo, firePlaceGo.layer);

            Transform furnaceTr = furnaceGo.transform;
            furnaceTr.localPosition = Vector3.zero;
            furnaceTr.localRotation = Quaternion.identity;

            float parentScale = Mathf.Max(0.0001f, fpTr.lossyScale.x);
            furnaceTr.localScale = Vector3.one * (TargetWorldScale / parentScale);

            // Ensure all renderers have the clean URP materials
            foreach (MeshRenderer mr in furnaceGo.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] shared = mr.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    string slotName = shared[i] != null ? shared[i].name : string.Empty;
                    if (materials.TryGetValue(slotName, out Material replacement) && shared[i] != replacement)
                    {
                        shared[i] = replacement;
                        changed = true;
                    }
                }
                if (changed)
                {
                    mr.sharedMaterials = shared;
                }
            }

            // Key reference parts inside FurnaceModel
            MeshRenderer ashBedMr = FindPartRenderer(furnaceTr, "AshBed");
            MeshRenderer grateBar3Mr = FindPartRenderer(furnaceTr, "GrateBar_3");
            MeshRenderer basePlateMr = FindPartRenderer(furnaceTr, "BasePlate");
            MeshRenderer topPipeMr = FindPartRenderer(furnaceTr, "StovepipeSeg_3");
            MeshRenderer chamberMr = FindPartRenderer(furnaceTr, "StoveBodyOpenChamber");

            if (ashBedMr == null || grateBar3Mr == null || basePlateMr == null || topPipeMr == null || chamberMr == null)
            {
                string err = $"[FurnaceSceneInstaller] Missing expected furnace submesh(es) in '{scenePath}'.";
                report.AppendLine(err);
                Debug.LogError(err);
                return false;
            }

            // Orient the furnace upright (+Y) and mouth facing roomFacingDir (FirePlaceV1.transform.right)
            Vector3 roomFacingDir = fpTr.right;
            roomFacingDir.y = 0f;
            if (roomFacingDir.sqrMagnitude < 1e-6f) roomFacingDir = new Vector3(-1f, 0f, -1f);
            roomFacingDir.Normalize();

            Quaternion bestRot = furnaceTr.rotation;
            float bestDot = -2f;
            float[] cardinalAngles = { 0f, 90f, 180f, 270f };
            float[] pitchAngles = { 0f, -90f, 90f, 180f };
            float[] rollAngles = { 0f, 90f, -90f, 180f };

            foreach (float pitch in pitchAngles)
            {
                foreach (float roll in rollAngles)
                {
                    foreach (float yaw in cardinalAngles)
                    {
                        Quaternion q = Quaternion.Euler(0f, yaw, 0f) * fpTr.rotation * Quaternion.Euler(pitch, 0f, roll);
                        furnaceTr.rotation = q;

                        Vector3 upDir = (topPipeMr.bounds.center - basePlateMr.bounds.center).normalized;
                        if (Vector3.Dot(upDir, Vector3.up) <= 0.99f)
                        {
                            continue;
                        }

                        Vector3 mouthDir = grateBar3Mr.bounds.center - ashBedMr.bounds.center;
                        mouthDir.y = 0f;
                        if (mouthDir.sqrMagnitude < 1e-6f) continue;
                        mouthDir.Normalize();

                        float dot = Vector3.Dot(mouthDir, roomFacingDir);
                        if (dot > bestDot)
                        {
                            bestDot = dot;
                            bestRot = q;
                        }
                    }
                }
            }

            furnaceTr.rotation = bestRot;
            if (bestDot <= 0.99f)
            {
                string err = $"[FurnaceSceneInstaller] Failed to align furnace mouth in '{scenePath}': bestDot={bestDot:F4} (expected > 0.99).";
                report.AppendLine(err);
                Debug.LogError(err);
                return false;
            }

            // Position vertically flush on the room floor (fpTr.position.y) and horizontally at fpTr.position
            Bounds combined = ComputeCombinedWorldBounds(furnaceGo);
            Vector3 delta = new Vector3(
                fpTr.position.x - combined.center.x,
                fpTr.position.y - combined.min.y,
                fpTr.position.z - combined.center.z
            );
            furnaceTr.position += delta;

            // Check corner wall clearance and nudge diagonally into room along roomFacingDir if too close to walls
            combined = ComputeCombinedWorldBounds(furnaceGo);
            float maxAllowedX = EastWallInnerX - WallClearance;
            float maxAllowedZ = NorthWallInnerZ - WallClearance;
            float nudgeDist = 0f;
            if (combined.max.x > maxAllowedX && roomFacingDir.x < -1e-4f)
            {
                float dX = (combined.max.x - maxAllowedX) / (-roomFacingDir.x);
                nudgeDist = Mathf.Max(nudgeDist, dX);
            }
            if (combined.max.z > maxAllowedZ && roomFacingDir.z < -1e-4f)
            {
                float dZ = (combined.max.z - maxAllowedZ) / (-roomFacingDir.z);
                nudgeDist = Mathf.Max(nudgeDist, dZ);
            }
            if (nudgeDist > 0f)
            {
                furnaceTr.position += roomFacingDir * nudgeDist;
                combined = ComputeCombinedWorldBounds(furnaceGo);
            }

            // Add BoxCollider sized cleanly to FurnaceModel bounds
            BoxCollider boxCol = furnaceGo.GetComponent<BoxCollider>();
            if (boxCol == null) boxCol = furnaceGo.AddComponent<BoxCollider>();
            Bounds localBounds = ComputeCombinedLocalBounds(furnaceGo);
            boxCol.center = localBounds.center;
            boxCol.size = localBounds.size;

            // Re-read post-placement world bounds of chamber & ashbed
            Bounds ashBedBounds = ashBedMr.bounds;
            Bounds chamberBounds = chamberMr.bounds;
            Bounds grateBounds = grateBar3Mr.bounds;

            Vector3 chamberBackDir = -roomFacingDir;
            float fireFloorY = ashBedBounds.max.y;
            float chamberHeight = chamberBounds.max.y - fireFloorY;
            Vector3 chamberCenter = ashBedBounds.center + chamberBackDir * 0.02f;

            // 1) Reposition & rescale Plane (ember bed)
            MeshRenderer planeMr = embersPlaneTr.GetComponent<MeshRenderer>();
            if (planeMr != null)
            {
                float currentHoriz = Mathf.Max(planeMr.bounds.size.x, planeMr.bounds.size.z);
                if (currentHoriz > 1e-4f)
                {
                    embersPlaneTr.localScale *= (0.40f / currentHoriz);
                }
                Bounds pb = planeMr.bounds;
                Vector3 planeShift = new Vector3(
                    chamberCenter.x - pb.center.x,
                    (fireFloorY - 0.01f) - pb.min.y,
                    chamberCenter.z - pb.center.z
                );
                embersPlaneTr.position += planeShift;
            }

            // 2) Reposition & rescale Cube.018 (firewood logs)
            MeshRenderer logsMr = logsTr.GetComponent<MeshRenderer>();
            if (logsMr != null)
            {
                float currentHoriz = Mathf.Max(logsMr.bounds.size.x, logsMr.bounds.size.z);
                if (currentHoriz > 1e-4f)
                {
                    logsTr.localScale *= (0.36f / currentHoriz);
                }
                Bounds lb = logsMr.bounds;
                Vector3 logsShift = new Vector3(
                    chamberCenter.x - lb.center.x,
                    (fireFloorY + 0.005f) - lb.min.y,
                    chamberCenter.z - lb.center.z
                );
                logsTr.position += logsShift;
            }

            // 3) Reposition & rescale VFX_Fire_Floor_02_Simple (fire effect + Light + AudioSource)
            vfxTr.position = new Vector3(chamberCenter.x, fireFloorY + 0.04f, chamberCenter.z);
            float originalParentScaleRef = 0.3004234f;
            float vfxScaleMultiplier = 0.45f * (originalParentScaleRef / parentScale);
            vfxTr.localScale = new Vector3(0.22407873f, 3.32863545f, 3.32863522f) * vfxScaleMultiplier;

            // Log verification summary
            Bounds finalPlaneBounds = planeMr != null ? planeMr.bounds : new Bounds();
            Bounds finalLogsBounds = logsMr != null ? logsMr.bounds : new Bounds();
            float eastClearance = EastWallInnerX - combined.max.x;
            float northClearance = NorthWallInnerZ - combined.max.z;

            string summary =
                $"[FurnaceSceneInstaller] Scene '{scene.name}' installed:\n" +
                $"  Furnace world bounds: min={combined.min:F3}, max={combined.max:F3}, size={combined.size:F3}, floorDelta={combined.min.y - fpTr.position.y:F4}\n" +
                $"  Facing dot={bestDot:F4}, EastWallClearance={eastClearance:F3}m, NorthWallClearance={northClearance:F3}m\n" +
                $"  Chamber world bounds: min={chamberBounds.min:F3}, max={chamberBounds.max:F3}, fireFloorY={fireFloorY:F3}, chamberH={chamberHeight:F3}, grateCenter={grateBounds.center:F3}\n" +
                $"  Plane bounds: min={finalPlaneBounds.min:F3}, max={finalPlaneBounds.max:F3}\n" +
                $"  Cube.018 bounds: min={finalLogsBounds.min:F3}, max={finalLogsBounds.max:F3}\n" +
                $"  VFX worldPos={vfxTr.position:F3}, lossyScale={vfxTr.lossyScale:F4}, children={vfxTr.childCount}";

            report.AppendLine(summary);
            Debug.Log(summary);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                string err = $"[FurnaceSceneInstaller] Failed to save scene '{scenePath}'.";
                report.AppendLine(err);
                Debug.LogError(err);
                return false;
            }

            return true;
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

        private static void DestroyChildIfExists(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child != null)
            {
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
        }

        private static MeshRenderer FindPartRenderer(Transform root, string partSuffix)
        {
            foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.name.EndsWith("__" + partSuffix, StringComparison.Ordinal) || mr.name == partSuffix)
                {
                    return mr;
                }
            }
            return null;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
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

        private static Bounds ComputeCombinedLocalBounds(GameObject rootGo)
        {
            Transform rootTr = rootGo.transform;
            Bounds local = new Bounds();
            bool initialized = false;

            foreach (MeshFilter mf in rootGo.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 worldCorner = mf.transform.TransformPoint(c + new Vector3(sx * e.x, sy * e.y, sz * e.z));
                    Vector3 localCorner = rootTr.InverseTransformPoint(worldCorner);
                    if (!initialized)
                    {
                        local = new Bounds(localCorner, Vector3.zero);
                        initialized = true;
                    }
                    else
                    {
                        local.Encapsulate(localCorner);
                    }
                }
            }
            return local;
        }
    }
}
