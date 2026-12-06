using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class FixCountertopDrawnShader
{
    private const string FlagPath = "ProjectSettings/FixCountertopDrawnShaderV1_Applied.flag";
    private const string ReportPath = "Temp/FixCountertopDrawnShaderReport.txt";
    private const string DayScenePath = "Assets/Scenes/01Day.unity";
    private const string TargetObjectName = "Assets_Proxy_Kitechen_CounterTop_B_Proxy_39";
    private const string DrawnMaterialPath = "Assets/Shaders/DrawnShader.mat";
    private const string DrawnShaderName = "Custom/DrawnShader";
    private const string OverlaySuffix = "_DrawnOverlay";

    static FixCountertopDrawnShader()
    {
        if (Application.isPlaying || File.Exists(FlagPath))
        {
            return;
        }

        EditorApplication.delayCall += TryRunOnLoad;
    }

    private static void TryRunOnLoad()
    {
        if (Application.isPlaying || File.Exists(FlagPath))
        {
            return;
        }

        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += TryRunOnLoad;
            return;
        }

        RunFix(fromMenu: false);
    }

    [MenuItem("Tools/DVDProject/Fix Countertop DrawnShader Coverage")]
    public static void RunFromMenu()
    {
        RunFix(fromMenu: true);
    }

    private static void RunFix(bool fromMenu)
    {
        Material drawnMat = AssetDatabase.LoadAssetAtPath<Material>(DrawnMaterialPath);
        if (drawnMat == null)
        {
            Debug.LogError($"[FixCountertopDrawnShader] Could not load DrawnShader material at '{DrawnMaterialPath}'. Aborting.");
            return;
        }

        Scene dayScene = SceneManager.GetSceneByPath(DayScenePath);
        bool openedAdditively = false;

        if (!dayScene.IsValid() || !dayScene.isLoaded)
        {
            if (!File.Exists(DayScenePath))
            {
                Debug.LogError($"[FixCountertopDrawnShader] Scene not found at '{DayScenePath}'. Aborting.");
                return;
            }

            dayScene = EditorSceneManager.OpenScene(DayScenePath, OpenSceneMode.Additive);
            openedAdditively = true;
        }

        StringBuilder report = new StringBuilder();
        report.AppendLine($"FixCountertopDrawnShader Report ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
        report.AppendLine($"Triggered from menu: {fromMenu}");
        report.AppendLine($"Scene: {DayScenePath} (openedAdditively={openedAdditively})");

        try
        {
            GameObject countertopRoot = FindInScene(dayScene, TargetObjectName);
            if (countertopRoot == null)
            {
                Debug.LogError($"[FixCountertopDrawnShader] Could not find '{TargetObjectName}' in '{DayScenePath}'. Aborting.");
                return;
            }

            if (PrefabUtility.IsAnyPrefabInstanceRoot(countertopRoot))
            {
                PrefabUtility.UnpackPrefabInstance(countertopRoot, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                report.AppendLine("Unpacked PrefabInstance completely.");
            }

            MeshRenderer[] allRenderers = countertopRoot.GetComponentsInChildren<MeshRenderer>(true);
            Dictionary<MeshRenderer, MeshRenderer> overlayByBase = new Dictionary<MeshRenderer, MeshRenderer>();

            int processedBaseCount = 0;
            for (int i = 0; i < allRenderers.Length; i++)
            {
                MeshRenderer baseMr = allRenderers[i];
                if (baseMr == null || baseMr.gameObject.name.EndsWith(OverlaySuffix, StringComparison.Ordinal))
                {
                    continue;
                }

                MeshFilter baseMf = baseMr.GetComponent<MeshFilter>();
                if (baseMf == null || baseMf.sharedMesh == null)
                {
                    report.AppendLine($"Skipped '{baseMr.gameObject.name}': missing MeshFilter/sharedMesh.");
                    continue;
                }

                int cleanedBaseMatCount = StripDrawnMaterials(baseMr, drawnMat);
                int subMeshCount = Mathf.Max(1, baseMf.sharedMesh.subMeshCount);

                MeshRenderer overlayMr = EnsureOverlayChild(baseMr, baseMf.sharedMesh, subMeshCount, drawnMat);
                overlayByBase[baseMr] = overlayMr;
                processedBaseCount++;

                report.AppendLine(
                    $"Base '{baseMr.gameObject.name}': subMeshCount={subMeshCount}, " +
                    $"baseMats={cleanedBaseMatCount}, overlay='{overlayMr.gameObject.name}' (mats={subMeshCount})"
                );
            }

            if (processedBaseCount == 0)
            {
                Debug.LogError($"[FixCountertopDrawnShader] Found '{TargetObjectName}', but no eligible MeshRenderers were processed. Aborting.");
                return;
            }

            LODGroup lodGroup = countertopRoot.GetComponent<LODGroup>();
            if (lodGroup != null)
            {
                LOD[] lods = lodGroup.GetLODs();
                for (int lodIdx = 0; lodIdx < lods.Length; lodIdx++)
                {
                    Renderer[] existing = lods[lodIdx].renderers;
                    List<Renderer> updated = new List<Renderer>();
                    HashSet<Renderer> seen = new HashSet<Renderer>();

                    if (existing != null)
                    {
                        for (int rIdx = 0; rIdx < existing.Length; rIdx++)
                        {
                            Renderer r = existing[rIdx];
                            if (r == null)
                            {
                                continue;
                            }

                            if (seen.Add(r))
                            {
                                updated.Add(r);
                            }

                            if (r is MeshRenderer baseMr && overlayByBase.TryGetValue(baseMr, out MeshRenderer overlayMr))
                            {
                                if (seen.Add(overlayMr))
                                {
                                    updated.Add(overlayMr);
                                }
                            }
                        }
                    }

                    lods[lodIdx].renderers = updated.ToArray();
                    report.AppendLine($"LOD{lodIdx}: rendererCount={updated.Count}");
                }

                lodGroup.SetLODs(lods);
                EditorUtility.SetDirty(lodGroup);
            }
            else
            {
                report.AppendLine("No LODGroup on root (overlays added as direct child MeshRenderers).");
            }

            EditorSceneManager.MarkSceneDirty(dayScene);
            bool saved = EditorSceneManager.SaveScene(dayScene);
            SceneView.RepaintAll();

            if (!saved)
            {
                Debug.LogError($"[FixCountertopDrawnShader] SaveScene returned false for '{DayScenePath}'. Flag not written.");
                return;
            }

            string flagDir = Path.GetDirectoryName(FlagPath);
            if (!string.IsNullOrEmpty(flagDir) && !Directory.Exists(flagDir))
            {
                Directory.CreateDirectory(flagDir);
            }
            File.WriteAllText(FlagPath, DateTime.Now.ToString("O"));

            string reportDir = Path.GetDirectoryName(ReportPath);
            if (!string.IsNullOrEmpty(reportDir) && !Directory.Exists(reportDir))
            {
                Directory.CreateDirectory(reportDir);
            }
            File.WriteAllText(ReportPath, report.ToString());

            Debug.Log($"[FixCountertopDrawnShader] Fixed '{TargetObjectName}' across {processedBaseCount} LOD mesh(es) and saved '{DayScenePath}'.");
        }
        finally
        {
            if (openedAdditively && dayScene.IsValid() && dayScene.isLoaded)
            {
                EditorSceneManager.CloseScene(dayScene, true);
            }
        }
    }

    private static GameObject FindInScene(Scene scene, string exactName)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject found = FindRecursive(roots[i].transform, exactName);
            if (found != null)
            {
                return found;
            }
        }
        return null;
    }

    private static GameObject FindRecursive(Transform current, string exactName)
    {
        if (current == null)
        {
            return null;
        }

        if (string.Equals(current.name, exactName, StringComparison.Ordinal))
        {
            return current.gameObject;
        }

        for (int i = 0; i < current.childCount; i++)
        {
            GameObject found = FindRecursive(current.GetChild(i), exactName);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private static bool IsDrawnMaterial(Material mat, Material targetDrawnMat)
    {
        if (mat == null)
        {
            return false;
        }

        if (mat == targetDrawnMat)
        {
            return true;
        }

        return mat.shader != null && string.Equals(mat.shader.name, DrawnShaderName, StringComparison.Ordinal);
    }

    private static int StripDrawnMaterials(MeshRenderer mr, Material drawnMat)
    {
        Material[] current = mr.sharedMaterials;
        if (current == null || current.Length == 0)
        {
            return 0;
        }

        List<Material> kept = new List<Material>(current.Length);
        for (int i = 0; i < current.Length; i++)
        {
            Material mat = current[i];
            if (mat != null && !IsDrawnMaterial(mat, drawnMat))
            {
                kept.Add(mat);
            }
        }

        if (kept.Count > 0)
        {
            mr.sharedMaterials = kept.ToArray();
            EditorUtility.SetDirty(mr);
            return kept.Count;
        }

        return current.Length;
    }

    private static MeshRenderer EnsureOverlayChild(MeshRenderer baseMr, Mesh mesh, int subMeshCount, Material drawnMat)
    {
        string overlayName = baseMr.gameObject.name + OverlaySuffix;
        Transform existing = baseMr.transform.Find(overlayName);
        GameObject overlayGo;

        if (existing != null)
        {
            overlayGo = existing.gameObject;
        }
        else
        {
            overlayGo = new GameObject(overlayName);
            overlayGo.transform.SetParent(baseMr.transform, false);
        }

        overlayGo.transform.localPosition = Vector3.zero;
        overlayGo.transform.localRotation = Quaternion.identity;
        overlayGo.transform.localScale = Vector3.one;
        overlayGo.layer = baseMr.gameObject.layer;

        StaticEditorFlags baseFlags = GameObjectUtility.GetStaticEditorFlags(baseMr.gameObject);
        GameObjectUtility.SetStaticEditorFlags(overlayGo, baseFlags & ~StaticEditorFlags.ContributeGI);

        MeshFilter overlayMf = overlayGo.GetComponent<MeshFilter>();
        if (overlayMf == null)
        {
            overlayMf = overlayGo.AddComponent<MeshFilter>();
        }
        overlayMf.sharedMesh = mesh;
        EditorUtility.SetDirty(overlayMf);

        MeshRenderer overlayMr = overlayGo.GetComponent<MeshRenderer>();
        if (overlayMr == null)
        {
            overlayMr = overlayGo.AddComponent<MeshRenderer>();
        }

        Material[] overlayMats = new Material[subMeshCount];
        for (int s = 0; s < subMeshCount; s++)
        {
            overlayMats[s] = drawnMat;
        }

        overlayMr.sharedMaterials = overlayMats;
        overlayMr.shadowCastingMode = ShadowCastingMode.Off;
        overlayMr.receiveShadows = false;
        overlayMr.lightProbeUsage = LightProbeUsage.Off;
        overlayMr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        EditorUtility.SetDirty(overlayMr);

        return overlayMr;
    }
}
