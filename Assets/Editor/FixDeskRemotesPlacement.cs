using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DVDProject.EditorTools
{
    [InitializeOnLoad]
    public static class FixDeskRemotesPlacement
    {
        private const string FlagFilePath = "ProjectSettings/FixDeskRemotesV1_Applied.flag";
        private const string ReportFilePath = "Temp/FixDeskRemotesReport.txt";

        private static readonly string[] TargetScenePaths =
        {
            "Assets/Scenes/01Day.unity",
            "Assets/Scenes/07Arcade.unity",
        };

        static FixDeskRemotesPlacement()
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

            RunFix();
        }

        [MenuItem("Tools/DVDProject/Fix Desk Remotes Rotation & Height")]
        public static void RunFix()
        {
            var report = new StringBuilder();
            string originalScenePath = SceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(originalScenePath))
            {
                originalScenePath = "Assets/Scenes/01Day.unity";
            }

            try
            {
                for (int s = 0; s < TargetScenePaths.Length; s++)
                {
                    FixInScene(TargetScenePaths[s], report);
                }

                WorldSpaceUpgradeMenu.ClearThumbnailCache();
                AssetDatabase.SaveAssets();

                if (!string.IsNullOrEmpty(originalScenePath) && SceneManager.GetActiveScene().path != originalScenePath)
                {
                    EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
                }

                report.AppendLine("STATUS: SUCCESS");
                Debug.Log("[FixDeskRemotesPlacement] STATUS: SUCCESS\n" + report);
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

        private static void FixInScene(string scenePath, StringBuilder report)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            GameObject remoteRoot = FindRemoteRootInScene(scene);
            if (remoteRoot == null)
            {
                throw new InvalidOperationException($"'remote' object not found in '{scenePath}'.");
            }

            // Measure XZ center and current minY from RemoteControlTV (T0)
            Transform t0 = remoteRoot.transform.Find("RemoteControlTV");
            if (t0 == null && remoteRoot.transform.childCount > 0)
            {
                t0 = remoteRoot.transform.GetChild(0);
            }
            if (t0 == null)
            {
                throw new InvalidOperationException($"No child remote models under 'remote' in '{scene.name}'.");
            }

            bool t0WasActive = t0.gameObject.activeSelf;
            t0.gameObject.SetActive(true);
            Bounds refBounds = ComputeCombinedWorldBounds(t0.gameObject);
            t0.gameObject.SetActive(t0WasActive);

            float cx = refBounds.center.x;
            float cz = refBounds.center.z;
            float currentMinY = refBounds.min.y;

            float surfaceY = DetectDeskSurfaceY(scene, remoteRoot.transform, cx, cz, currentMinY, report);
            float targetBottomY = surfaceY + 0.001f;

            Bounds t0LocalBounds = default;
            int updatedCount = 0;

            for (int i = 0; i < remoteRoot.transform.childCount; i++)
            {
                Transform ch = remoteRoot.transform.GetChild(i);
                if (ch == null || !ch.name.StartsWith("RemoteControlTV", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                GameObject wgo = ch.gameObject;
                bool wasActive = wgo.activeSelf;
                wgo.SetActive(true);

                // Rotate 180 deg around world Y so IR tip points toward the TV
                wgo.transform.Rotate(0f, 180f, 0f, Space.World);

                // Seat bottom flush on desk top (targetBottomY) and keep XZ centered on (cx, cz)
                Bounds wb = ComputeCombinedWorldBounds(wgo);
                wgo.transform.position += new Vector3(
                    cx - wb.center.x,
                    targetBottomY - wb.min.y,
                    cz - wb.center.z);

                if (ch == t0)
                {
                    Bounds finalT0 = ComputeCombinedWorldBounds(wgo);
                    t0LocalBounds = TransformWorldBoundsToLocal(remoteRoot.transform, finalT0);
                    report.AppendLine(
                        $"Scene '{scene.name}' T0 after fix: center=({finalT0.center.x:F3}, {finalT0.center.y:F3}, {finalT0.center.z:F3}), minY={finalT0.min.y:F4}, maxY={finalT0.max.y:F4}, worldYaw={wgo.transform.eulerAngles.y:F1}");
                }

                wgo.SetActive(wasActive);
                if (PrefabUtility.IsPartOfPrefabInstance(wgo))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(wgo.transform);
                }
                EditorUtility.SetDirty(wgo);
                updatedCount++;
            }

            // Refit remote root BoxCollider cleanly around updated T0 local bounds
            BoxCollider remoteBox = remoteRoot.GetComponent<BoxCollider>();
            if (remoteBox != null && t0LocalBounds.size.sqrMagnitude > 1e-6f)
            {
                Vector3 pLossy = remoteRoot.transform.lossyScale;
                float invX = Mathf.Abs(pLossy.x) > 1e-5f ? 1f / pLossy.x : 1f;
                float invY = Mathf.Abs(pLossy.y) > 1e-5f ? 1f / pLossy.y : 1f;
                float invZ = Mathf.Abs(pLossy.z) > 1e-5f ? 1f / pLossy.z : 1f;
                Vector3 padded = t0LocalBounds.size * 1.15f;
                remoteBox.center = t0LocalBounds.center;
                remoteBox.size = new Vector3(
                    Mathf.Max(padded.x, 0.14f * invX),
                    Mathf.Max(padded.y, 0.08f * invY),
                    Mathf.Max(padded.z, 0.24f * invZ));
                EditorUtility.SetDirty(remoteBox);
            }

            // Also sync initialWorldScale on UpgradeManager RemoteUpgrade tiers if needed (scales didn't change, only pos/rot)
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException($"Failed to save scene '{scenePath}'.");
            }

            report.AppendLine($"Scene '{scene.name}': fixed {updatedCount} remotes at surfaceY={surfaceY:F4} (targetBottomY={targetBottomY:F4}, oldMinY={currentMinY:F4}).");
        }

        private static float DetectDeskSurfaceY(
            Scene scene,
            Transform remoteRoot,
            float cx,
            float cz,
            float fallbackMinY,
            StringBuilder report)
        {
            float bestColliderY = float.NegativeInfinity;
            string bestColliderName = null;
            Ray downRay = new Ray(new Vector3(cx, 1.45f, cz), Vector3.down);

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Collider[] cols = root.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                {
                    Collider c = cols[i];
                    if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                    if (c.transform == remoteRoot || c.transform.IsChildOf(remoteRoot)) continue;

                    if (c.Raycast(downRay, out RaycastHit hit, 1.0f))
                    {
                        if (hit.point.y >= 0.55f && hit.point.y <= 1.35f && hit.point.y > bestColliderY)
                        {
                            bestColliderY = hit.point.y;
                            bestColliderName = c.gameObject.name;
                        }
                    }
                }
            }

            float bestMeshY = float.NegativeInfinity;
            string bestMeshName = null;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                MeshRenderer[] rends = root.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    MeshRenderer mr = rends[i];
                    if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                    if (mr.transform == remoteRoot || mr.transform.IsChildOf(remoteRoot)) continue;
                    if (mr.name.IndexOf("towel", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    Bounds b = mr.bounds;
                    if (b.max.y < 0.55f || b.max.y > 1.35f || b.size.y >= 1.3f) continue;
                    if (cx < b.min.x - 0.01f || cx > b.max.x + 0.01f || cz < b.min.z - 0.01f || cz > b.max.z + 0.01f) continue;

                    float candidateY = float.NegativeInfinity;
                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable)
                    {
                        if (TryRaycastMeshDown(mf.sharedMesh, mr.transform.localToWorldMatrix, cx, cz, 1.45f, out float triY))
                        {
                            if (triY >= 0.55f && triY <= 1.35f) candidateY = triY;
                        }
                    }
                    else if (b.size.x < 4.0f && b.size.z < 4.0f)
                    {
                        candidateY = b.max.y;
                    }

                    if (candidateY > bestMeshY)
                    {
                        bestMeshY = candidateY;
                        bestMeshName = mr.gameObject.name;
                    }
                }
            }

            float chosenY = Mathf.Max(bestColliderY, bestMeshY);
            if (float.IsNegativeInfinity(chosenY))
            {
                chosenY = fallbackMinY + 0.020f;
                report.AppendLine($"Scene '{scene.name}' desk surface fallback used: {chosenY:F4}");
            }
            else
            {
                report.AppendLine(
                    $"Scene '{scene.name}' desk surface detected: {chosenY:F4} (colliderHit='{bestColliderName ?? "none"}':{bestColliderY:F4}, meshHit='{bestMeshName ?? "none"}':{bestMeshY:F4})");
            }
            return chosenY;
        }

        private static bool TryRaycastMeshDown(
            Mesh mesh,
            Matrix4x4 localToWorld,
            float wx,
            float wz,
            float startY,
            out float hitY)
        {
            hitY = float.NegativeInfinity;
            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            if (verts == null || tris == null || tris.Length < 3) return false;

            bool any = false;
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = localToWorld.MultiplyPoint3x4(verts[tris[i]]);
                Vector3 b = localToWorld.MultiplyPoint3x4(verts[tris[i + 1]]);
                Vector3 c = localToWorld.MultiplyPoint3x4(verts[tris[i + 2]]);

                // Quick 2D XZ bounding check
                float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
                float maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                if (wx < minX || wx > maxX) continue;
                float minZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z));
                float maxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                if (wz < minZ || wz > maxZ) continue;

                // Barycentric coordinates in XZ plane
                float v0x = c.x - a.x, v0z = c.z - a.z;
                float v1x = b.x - a.x, v1z = b.z - a.z;
                float v2x = wx - a.x,  v2z = wz - a.z;

                float dot00 = v0x * v0x + v0z * v0z;
                float dot01 = v0x * v1x + v0z * v1z;
                float dot02 = v0x * v2x + v0z * v2z;
                float dot11 = v1x * v1x + v1z * v1z;
                float dot12 = v1x * v2x + v1z * v2z;

                float denom = dot00 * dot11 - dot01 * dot01;
                if (Mathf.Abs(denom) < 1e-10f) continue;

                float invDenom = 1f / denom;
                float u = (dot11 * dot02 - dot01 * dot12) * invDenom;
                float v = (dot00 * dot12 - dot01 * dot02) * invDenom;
                if (u >= -1e-4f && v >= -1e-4f && (u + v) <= 1.0001f)
                {
                    float y = a.y + u * (c.y - a.y) + v * (b.y - a.y);
                    if (y <= startY && y > hitY)
                    {
                        hitY = y;
                        any = true;
                    }
                }
            }
            return any;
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
