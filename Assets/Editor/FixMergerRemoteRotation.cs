using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class FixMergerRemoteRotation
{
    private const string FlagPath = "ProjectSettings/FixMergerRemoteRotationV1_Applied.flag";
    private const string ReportPath = "Temp/FixMergerRemoteRotationReport.txt";
    private const string TargetRemoteName = "RemoteControlTV_Tier6";
    private const string TargetChildName = "Model";

    private static readonly string[] ScenePaths =
    {
        "Assets/Scenes/01Day.unity",
        "Assets/Scenes/07Arcade.unity"
    };

    static FixMergerRemoteRotation()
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

    [MenuItem("Tools/DVDProject/Fix Merger Remote Rotation")]
    public static void RunFromMenu()
    {
        RunFix(fromMenu: true);
    }

    private static void RunFix(bool fromMenu)
    {
        StringBuilder report = new StringBuilder();
        report.AppendLine($"FixMergerRemoteRotation Report ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
        report.AppendLine($"Triggered from menu: {fromMenu}");

        bool allSucceeded = true;

        for (int s = 0; s < ScenePaths.Length; s++)
        {
            string scenePath = ScenePaths[s];
            if (!File.Exists(scenePath))
            {
                Debug.LogError($"[FixMergerRemoteRotation] Scene not found at '{scenePath}'.");
                report.AppendLine($"FAILED: Scene missing '{scenePath}'");
                allSucceeded = false;
                continue;
            }

            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool openedAdditively = false;

            if (!scene.IsValid() || !scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                openedAdditively = true;
            }

            try
            {
                GameObject tier6 = FindInScene(scene, TargetRemoteName);
                if (tier6 == null)
                {
                    Debug.LogError($"[FixMergerRemoteRotation] Could not find '{TargetRemoteName}' in '{scenePath}'.");
                    report.AppendLine($"FAILED: '{TargetRemoteName}' not found in '{scenePath}'");
                    allSucceeded = false;
                    continue;
                }

                Transform modelTr = tier6.transform.Find(TargetChildName);
                if (modelTr == null)
                {
                    Debug.LogError($"[FixMergerRemoteRotation] Could not find child '{TargetChildName}' under '{TargetRemoteName}' in '{scenePath}'.");
                    report.AppendLine($"FAILED: '{TargetChildName}' not found under '{TargetRemoteName}' in '{scenePath}'");
                    allSucceeded = false;
                    continue;
                }

                Quaternion beforeRot = modelTr.localRotation;
                modelTr.localRotation = Quaternion.identity;
                EditorUtility.SetDirty(modelTr);

                EditorSceneManager.MarkSceneDirty(scene);
                bool saved = EditorSceneManager.SaveScene(scene);
                if (!saved)
                {
                    Debug.LogError($"[FixMergerRemoteRotation] SaveScene returned false for '{scenePath}'.");
                    report.AppendLine($"FAILED: SaveScene failed for '{scenePath}'");
                    allSucceeded = false;
                    continue;
                }

                report.AppendLine($"OK: '{scenePath}' -> {TargetRemoteName}/{TargetChildName} localRotation {beforeRot} -> {modelTr.localRotation}");
            }
            finally
            {
                if (openedAdditively && scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        SceneView.RepaintAll();

        string reportDir = Path.GetDirectoryName(ReportPath);
        if (!string.IsNullOrEmpty(reportDir) && !Directory.Exists(reportDir))
        {
            Directory.CreateDirectory(reportDir);
        }
        File.WriteAllText(ReportPath, report.ToString());

        if (allSucceeded)
        {
            string flagDir = Path.GetDirectoryName(FlagPath);
            if (!string.IsNullOrEmpty(flagDir) && !Directory.Exists(flagDir))
            {
                Directory.CreateDirectory(flagDir);
            }
            File.WriteAllText(FlagPath, DateTime.Now.ToString("O"));
            Debug.Log("[FixMergerRemoteRotation] Flipped RemoteControlTV_Tier6/Model to localRotation identity in both 01Day and 07Arcade.");
        }
        else
        {
            Debug.LogError("[FixMergerRemoteRotation] One or more scenes failed; flag was NOT written. See Temp/FixMergerRemoteRotationReport.txt.");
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
}
