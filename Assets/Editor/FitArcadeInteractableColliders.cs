#if UNITY_EDITOR
using System;
using Story;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Manual Editor helper to refit BoxColliders on moved interactable props in the active scene
/// tightly around their rendered mesh bounds with a uniform 5% safety margin (1.05x).
/// Run via: Tools -> Refit Interactable Colliders in Active Scene (5% Margin)
/// </summary>
public static class FitArcadeInteractableColliders
{
    private const float MarginMultiplier = 1.05f;

    [MenuItem("Tools/Refit Interactable Colliders in Active Scene (5% Margin)")]
    public static void RefitInActiveScene()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("[FitArcadeInteractableColliders] Exit Play Mode first.");
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid()) return;

        int updated = 0;

        // 1. KitchenPhone -> fit BoxCollider around active/inactive child renderers (excluding unrelated TV/room objects)
        KitchenPhone phone = UnityEngine.Object.FindObjectOfType<KitchenPhone>(true);
        if (phone != null)
        {
            BoxCollider box = phone.GetComponent<BoxCollider>();
            if (box != null && FitBoxToRenderers(phone.transform, phone.GetComponentsInChildren<Renderer>(true), box))
            {
                updated++;
            }
        }

        // 2. General InteractableObject props with their own child mesh renderers (skip trigger-only volume stations & UI/doors)
        InteractableObject[] interactables = UnityEngine.Object.FindObjectsOfType<InteractableObject>(true);
        for (int i = 0; i < interactables.Length; i++)
        {
            InteractableObject io = interactables[i];
            if (io == null) continue;
            if (io.GetComponent<KitchenPhone>() != null) continue;
            if (io.GetComponent<TVFocusController>() != null) continue;

            BoxCollider box = io.GetComponent<BoxCollider>();
            if (box == null) continue;

            Renderer[] renderers = io.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0) continue;

            // Only refit props that actually have enabled renderers inside themselves
            if (FitBoxToRenderers(io.transform, renderers, box))
            {
                updated++;
            }
        }

        // 3. Buyable consumables without scene-root renderers directly on inactive/active root: ensure matching world position if paired
        BuyableBoosterProp[] buyables = UnityEngine.Object.FindObjectsOfType<BuyableBoosterProp>(true);
        for (int i = 0; i < buyables.Length; i++)
        {
            BuyableBoosterProp b = buyables[i];
            if (b == null || b.unlockedPropObject == null) continue;
            Transform actTr = b.unlockedPropObject.transform;
            if ((actTr.position - b.transform.position).sqrMagnitude > 0.0001f)
            {
                Undo.RecordObject(actTr, "Align Active Consumable Transform");
                actTr.position = b.transform.position;
                EditorUtility.SetDirty(actTr);
                updated++;
            }
        }

        if (updated > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
        }

        Debug.Log($"[FitArcadeInteractableColliders] Updated {updated} interactable collider/transform alignment(s) in '{scene.name}'.");
    }

    private static bool FitBoxToRenderers(Transform root, Renderer[] renderers, BoxCollider box)
    {
        if (root == null || box == null || renderers == null || renderers.Length == 0) return false;

        bool hasPoint = false;
        Vector3 minLocal = Vector3.zero;
        Vector3 maxLocal = Vector3.zero;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            if (r is ParticleSystemRenderer) continue;

            Bounds b = r.bounds;
            if (b.size.sqrMagnitude < 0.000001f) continue;

            Vector3 ext = b.extents;
            Vector3 c = b.center;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 cornerWorld = new Vector3(c.x + sx * ext.x, c.y + sy * ext.y, c.z + sz * ext.z);
                Vector3 cornerLocal = root.InverseTransformPoint(cornerWorld);
                if (!hasPoint)
                {
                    minLocal = maxLocal = cornerLocal;
                    hasPoint = true;
                }
                else
                {
                    minLocal = Vector3.Min(minLocal, cornerLocal);
                    maxLocal = Vector3.Max(maxLocal, cornerLocal);
                }
            }
        }

        if (!hasPoint) return false;

        Vector3 newCenter = (minLocal + maxLocal) * 0.5f;
        Vector3 newSize = (maxLocal - minLocal) * MarginMultiplier;
        newSize.x = Mathf.Max(0.02f, newSize.x);
        newSize.y = Mathf.Max(0.02f, newSize.y);
        newSize.z = Mathf.Max(0.02f, newSize.z);

        Undo.RecordObject(box, "Fit BoxCollider to Mesh (5% Margin)");
        box.center = newCenter;
        box.size = newSize;
        EditorUtility.SetDirty(box);
        return true;
    }
}
#endif
