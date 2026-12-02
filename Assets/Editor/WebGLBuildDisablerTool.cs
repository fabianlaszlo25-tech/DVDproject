using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Non-destructive WebGL pre-build exclusion manager and Editor highlighter.
/// Allows selecting single or multiple scene objects, storing them in a JSON exclusion list,
/// highlighting them in both Scene View and Hierarchy, and automatically disabling them
/// ONLY during WebGL builds without altering or deleting anything in Editor scenes.
/// </summary>
[InitializeOnLoad]
public class WebGLBuildDisablerTool : EditorWindow, IProcessSceneWithReport
{
    public const string STATE_JSON_PATH = "Assets/Shaders/WebGLBuildExclusions.json";

    public int callbackOrder => 20;

    [Serializable]
    public class ExcludedObjectRecord
    {
        public string key;
        public string globalObjectId;
        public string scenePath;
        public string hierarchyPath;
        public string indexedHierarchyPath;
        public string objectName;
        public string addedTimestamp;
    }

    [Serializable]
    public class WebGLBuildExclusionDatabase
    {
        public bool enableInWebGLBuild = true;
        public bool highlightInEditor = true;
        public bool showSceneLabels = true;
        public Color highlightColor = new Color(1f, 0.30f, 0.15f, 1f);
        public List<ExcludedObjectRecord> records = new List<ExcludedObjectRecord>();
    }

    private static WebGLBuildExclusionDatabase _db;
    private static readonly Dictionary<string, ExcludedObjectRecord> _recordsByKey = new Dictionary<string, ExcludedObjectRecord>();
    private static readonly HashSet<int> _excludedInstanceIds = new HashSet<int>();
    private static readonly HashSet<int> _descendantOfExcludedIds = new HashSet<int>();
    private static readonly Dictionary<string, GameObject> _resolvedByKey = new Dictionary<string, GameObject>();

    private static bool _sceneCacheDirty = true;
    private static GUIStyle _sceneLabelStyle;
    private static GUIStyle _hierarchyBadgeStyle;
    private static GUIStyle _hierarchyChildHintStyle;

    private Vector2 _listScrollPos;
    private string _searchFilter = string.Empty;
    private bool _currentSceneOnly = false;

    static WebGLBuildDisablerTool()
    {
        EditorApplication.delayCall += InitializeToolOnLoad;
        EditorSceneManager.sceneOpened += OnSceneOpened;
        EditorSceneManager.sceneClosed += OnSceneClosed;
        EditorSceneManager.sceneSaved += OnSceneSaved;
        EditorApplication.hierarchyChanged += OnHierarchyChanged;
        Selection.selectionChanged += OnSelectionChanged;
        SceneView.duringSceneGui += OnSceneGUI;
        EditorApplication.hierarchyWindowItemOnGUI += OnHierarchyWindowItemGUI;
    }

    private static void InitializeToolOnLoad()
    {
        LoadDatabase();
        MarkSceneCacheDirty();
        RepaintAllViews();
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        MarkSceneCacheDirty();
        RepaintAllViews();
    }

    private static void OnSceneClosed(Scene scene)
    {
        MarkSceneCacheDirty();
        RepaintAllViews();
    }

    private static void OnSceneSaved(Scene scene)
    {
        RefreshSavedSceneIdentifiers(scene);
        MarkSceneCacheDirty();
        RepaintAllViews();
    }

    private static void OnHierarchyChanged()
    {
        MarkSceneCacheDirty();
    }

    private static void OnSelectionChanged()
    {
        RepaintOpenWindows();
    }

    // ========================================================================
    // Menu Items & Hierarchy Context Menu
    // ========================================================================

    [MenuItem("Tools/WebGL Object Disabler/Open WebGL Object Disabler...", priority = 105)]
    public static void OpenWindow()
    {
        WebGLBuildDisablerTool window = GetWindow<WebGLBuildDisablerTool>("WebGL Disabler");
        window.minSize = new Vector2(430f, 520f);
        window.Show();
    }

    [MenuItem("Tools/WebGL Object Disabler/Add Selected Object(s) to WebGL Disable List", priority = 120)]
    public static void MenuAddSelected()
    {
        AddSelectedObjectsToExclusionList();
    }

    [MenuItem("Tools/WebGL Object Disabler/Add Selected Object(s) to WebGL Disable List", true)]
    public static bool ValidateMenuAddSelected()
    {
        return GetSelectedValidSceneObjects().Count > 0;
    }

    [MenuItem("Tools/WebGL Object Disabler/Remove Selected Object(s) from WebGL Disable List", priority = 121)]
    public static void MenuRemoveSelected()
    {
        RemoveSelectedObjectsFromExclusionList();
    }

    [MenuItem("Tools/WebGL Object Disabler/Remove Selected Object(s) from WebGL Disable List", true)]
    public static bool ValidateMenuRemoveSelected()
    {
        return GetSelectedValidSceneObjects().Count > 0;
    }

    [MenuItem("Tools/WebGL Object Disabler/Toggle Highlight Excluded Objects", priority = 135)]
    public static void MenuToggleHighlight()
    {
        LoadDatabase();
        _db.highlightInEditor = !_db.highlightInEditor;
        SaveDatabase();
        RepaintAllViews();
    }

    [MenuItem("GameObject/WebGL Object Disabler/Add Selected to WebGL Disable List", false, 48)]
    public static void ContextAddSelected(MenuCommand command)
    {
        if (command != null && command.context != null && Selection.gameObjects.Length > 1 && command.context != Selection.gameObjects[0])
            return;

        AddSelectedObjectsToExclusionList();
    }

    [MenuItem("GameObject/WebGL Object Disabler/Add Selected to WebGL Disable List", true)]
    public static bool ValidateContextAddSelected()
    {
        return GetSelectedValidSceneObjects().Count > 0;
    }

    [MenuItem("GameObject/WebGL Object Disabler/Remove Selected from WebGL Disable List", false, 49)]
    public static void ContextRemoveSelected(MenuCommand command)
    {
        if (command != null && command.context != null && Selection.gameObjects.Length > 1 && command.context != Selection.gameObjects[0])
            return;

        RemoveSelectedObjectsFromExclusionList();
    }

    [MenuItem("GameObject/WebGL Object Disabler/Remove Selected from WebGL Disable List", true)]
    public static bool ValidateContextRemoveSelected()
    {
        return GetSelectedValidSceneObjects().Count > 0;
    }

    // ========================================================================
    // WebGL Build Hook (IProcessSceneWithReport)
    // ========================================================================

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        // Only modify scenes during actual WebGL player builds (Unity invokes with report == null in Play Mode)
        if (report == null)
            return;

        if (report.summary.platform != BuildTarget.WebGL)
            return;

        LoadDatabase();
        if (!_db.enableInWebGLBuild || _db.records == null || _db.records.Count == 0)
            return;

        List<ExcludedObjectRecord> sceneRecords = new List<ExcludedObjectRecord>();
        for (int i = 0; i < _db.records.Count; i++)
        {
            ExcludedObjectRecord rec = _db.records[i];
            if (rec != null && SceneMatchesRecord(scene, rec.scenePath))
            {
                sceneRecords.Add(rec);
            }
        }

        if (sceneRecords.Count == 0)
            return;

        BuildSceneTransformMaps(
            scene,
            includeGlobalIds: true,
            out Dictionary<string, GameObject> byGlobalId,
            out Dictionary<string, GameObject> byIndexedPath,
            out Dictionary<string, GameObject> byPlainPath);

        int disabledCount = 0;
        for (int i = 0; i < sceneRecords.Count; i++)
        {
            ExcludedObjectRecord rec = sceneRecords[i];
            GameObject targetGo = ResolveFromSceneMaps(rec, byGlobalId, byIndexedPath, byPlainPath);
            if (targetGo == null)
                continue;

            if (targetGo.activeSelf)
            {
                targetGo.SetActive(false);
            }
            disabledCount++;
        }

        if (disabledCount > 0)
        {
            Debug.Log($"[WebGLBuildDisablerTool] WebGL Build: Disabled {disabledCount} excluded object(s) in scene '{scene.name}'.");
        }
    }

    // ========================================================================
    // Database Persistence
    // ========================================================================

    private static void LoadDatabase()
    {
        if (_db != null)
            return;

        if (File.Exists(STATE_JSON_PATH))
        {
            try
            {
                string json = File.ReadAllText(STATE_JSON_PATH);
                _db = JsonUtility.FromJson<WebGLBuildExclusionDatabase>(json);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WebGLBuildDisablerTool] Failed to read exclusion database, creating fresh database: {e.Message}");
            }
        }

        if (_db == null)
        {
            _db = new WebGLBuildExclusionDatabase();
        }

        RebuildRecordsDictionary();
    }

    private static void RebuildRecordsDictionary()
    {
        _recordsByKey.Clear();
        if (_db.records == null)
        {
            _db.records = new List<ExcludedObjectRecord>();
            return;
        }

        for (int i = _db.records.Count - 1; i >= 0; i--)
        {
            ExcludedObjectRecord rec = _db.records[i];
            if (rec == null || string.IsNullOrEmpty(rec.key))
            {
                _db.records.RemoveAt(i);
                continue;
            }
            _recordsByKey[rec.key] = rec;
        }
    }

    private static void SaveDatabase()
    {
        if (_db == null)
            return;

        _db.records = new List<ExcludedObjectRecord>(_recordsByKey.Values);

        try
        {
            string dir = Path.GetDirectoryName(STATE_JSON_PATH);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(STATE_JSON_PATH, JsonUtility.ToJson(_db, true));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[WebGLBuildDisablerTool] Could not save exclusion database: {e.Message}");
        }

        MarkSceneCacheDirty();
    }

    // ========================================================================
    // Selection Add / Remove / Lookup
    // ========================================================================

    public static void AddSelectedObjectsToExclusionList()
    {
        LoadDatabase();
        List<GameObject> selected = GetSelectedValidSceneObjects();
        if (selected.Count == 0)
            return;

        int added = 0;
        for (int i = 0; i < selected.Count; i++)
        {
            GameObject go = selected[i];
            if (FindRecordForGameObject(go) != null)
                continue;

            ExcludedObjectRecord rec = CreateRecord(go);
            _recordsByKey[rec.key] = rec;
            added++;
        }

        if (added > 0)
        {
            SaveDatabase();
            RepaintAllViews();
            Debug.Log($"[WebGLBuildDisablerTool] Added {added} object(s) to the WebGL disable list (untouched in Editor).");
        }
    }

    public static void RemoveSelectedObjectsFromExclusionList()
    {
        LoadDatabase();
        List<GameObject> selected = GetSelectedValidSceneObjects();
        if (selected.Count == 0)
            return;

        int removed = 0;
        for (int i = 0; i < selected.Count; i++)
        {
            ExcludedObjectRecord existing = FindRecordForGameObject(selected[i]);
            if (existing != null && _recordsByKey.Remove(existing.key))
            {
                removed++;
            }
        }

        if (removed > 0)
        {
            SaveDatabase();
            RepaintAllViews();
            Debug.Log($"[WebGLBuildDisablerTool] Removed {removed} object(s) from the WebGL disable list.");
        }
    }

    private static List<GameObject> GetSelectedValidSceneObjects()
    {
        List<GameObject> result = new List<GameObject>();
        GameObject[] raw = Selection.gameObjects;
        if (raw == null || raw.Length == 0)
            return result;

        for (int i = 0; i < raw.Length; i++)
        {
            GameObject go = raw[i];
            if (IsValidSceneObject(go))
            {
                result.Add(go);
            }
        }
        return result;
    }

    private static bool IsValidSceneObject(GameObject go)
    {
        if (go == null || EditorUtility.IsPersistent(go))
            return false;

        Scene scene = go.scene;
        return scene.IsValid() && scene.isLoaded;
    }

    private static void ComputeIdentifiers(
        GameObject go,
        out string key,
        out string globalIdStr,
        out string scenePath,
        out string plainPath,
        out string indexedPath)
    {
        scenePath = GetSceneIdentifier(go.scene);
        plainPath = GetHierarchyPath(go.transform, includeSiblingIndices: false);
        indexedPath = GetHierarchyPath(go.transform, includeSiblingIndices: true);

        GlobalObjectId gid = GlobalObjectId.GetGlobalObjectIdSlow(go);
        globalIdStr = gid.ToString();
        bool hasValidGid = gid.identifierType != 0 && gid.targetObjectId != 0;

        key = hasValidGid ? globalIdStr : $"{scenePath}::{indexedPath}";
    }

    private static ExcludedObjectRecord CreateRecord(GameObject go)
    {
        ComputeIdentifiers(
            go,
            out string key,
            out string globalIdStr,
            out string scenePath,
            out string plainPath,
            out string indexedPath);

        return new ExcludedObjectRecord
        {
            key = key,
            globalObjectId = globalIdStr,
            scenePath = scenePath,
            hierarchyPath = plainPath,
            indexedHierarchyPath = indexedPath,
            objectName = go.name,
            addedTimestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        };
    }

    private static ExcludedObjectRecord FindRecordForGameObject(GameObject go)
    {
        if (go == null)
            return null;

        ComputeIdentifiers(
            go,
            out string key,
            out string globalIdStr,
            out string scenePath,
            out string plainPath,
            out string indexedPath);

        if (_recordsByKey.TryGetValue(key, out ExcludedObjectRecord exact))
            return exact;

        foreach (ExcludedObjectRecord rec in _recordsByKey.Values)
        {
            if (rec == null)
                continue;

            if (!string.IsNullOrEmpty(rec.globalObjectId) &&
                !IsZeroTargetGlobalIdString(rec.globalObjectId) &&
                string.Equals(rec.globalObjectId, globalIdStr, StringComparison.Ordinal))
            {
                return rec;
            }

            if (SceneMatchesRecord(go.scene, rec.scenePath) &&
                string.Equals(rec.indexedHierarchyPath, indexedPath, StringComparison.Ordinal))
            {
                return rec;
            }
        }

        // Last check: cached resolution match
        foreach (var kvp in _resolvedByKey)
        {
            if (kvp.Value == go && _recordsByKey.TryGetValue(kvp.Key, out ExcludedObjectRecord cachedRec))
                return cachedRec;
        }

        return null;
    }

    private static void RefreshSavedSceneIdentifiers(Scene savedScene)
    {
        if (!savedScene.IsValid() || !savedScene.isLoaded)
            return;

        LoadDatabase();
        if (_db.records == null || _db.records.Count == 0)
            return;

        bool changed = false;
        Dictionary<string, GameObject> byIndexed = null;
        Dictionary<string, GameObject> byPlain = null;

        List<ExcludedObjectRecord> currentRecords = new List<ExcludedObjectRecord>(_recordsByKey.Values);
        for (int i = 0; i < currentRecords.Count; i++)
        {
            ExcludedObjectRecord rec = currentRecords[i];
            if (rec == null || !SceneMatchesRecord(savedScene, rec.scenePath))
                continue;

            if (!IsZeroTargetGlobalIdString(rec.globalObjectId))
                continue;

            if (byIndexed == null)
            {
                BuildSceneTransformMaps(savedScene, includeGlobalIds: false, out _, out byIndexed, out byPlain);
            }

            GameObject resolved = ResolveFromSceneMaps(rec, null, byIndexed, byPlain);
            if (resolved == null)
                continue;

            GlobalObjectId gid = GlobalObjectId.GetGlobalObjectIdSlow(resolved);
            if (gid.identifierType != 0 && gid.targetObjectId != 0)
            {
                string oldKey = rec.key;
                string newGid = gid.ToString();
                _recordsByKey.Remove(oldKey);

                rec.globalObjectId = newGid;
                rec.key = newGid;
                rec.scenePath = GetSceneIdentifier(savedScene);
                rec.hierarchyPath = GetHierarchyPath(resolved.transform, false);
                rec.indexedHierarchyPath = GetHierarchyPath(resolved.transform, true);
                rec.objectName = resolved.name;
                _recordsByKey[rec.key] = rec;
                changed = true;
            }
        }

        if (changed)
        {
            SaveDatabase();
        }
    }

    // ========================================================================
    // Cached Resolution & Highlighting (Scene View + Hierarchy)
    // ========================================================================

    private static void MarkSceneCacheDirty()
    {
        _sceneCacheDirty = true;
    }

    private static void EnsureSceneCacheUpToDate()
    {
        if (!_sceneCacheDirty)
            return;

        _sceneCacheDirty = false;
        RebuildLoadedSceneCaches();
    }

    private static void RebuildLoadedSceneCaches()
    {
        _excludedInstanceIds.Clear();
        _descendantOfExcludedIds.Clear();
        _resolvedByKey.Clear();

        LoadDatabase();
        if (_recordsByKey.Count == 0)
            return;

        int loadedSceneCount = SceneManager.sceneCount;
        if (loadedSceneCount == 0)
            return;

        List<Scene> loadedScenes = new List<Scene>(loadedSceneCount);
        for (int i = 0; i < loadedSceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.IsValid() && s.isLoaded)
            {
                loadedScenes.Add(s);
            }
        }

        if (loadedScenes.Count == 0)
            return;

        Dictionary<string, Dictionary<string, GameObject>> indexedMapsByScene = null;
        Dictionary<string, Dictionary<string, GameObject>> plainMapsByScene = null;

        foreach (ExcludedObjectRecord rec in _recordsByKey.Values)
        {
            if (rec == null)
                continue;

            Scene matchedScene = default;
            bool sceneLoaded = false;
            for (int i = 0; i < loadedScenes.Count; i++)
            {
                if (SceneMatchesRecord(loadedScenes[i], rec.scenePath))
                {
                    matchedScene = loadedScenes[i];
                    sceneLoaded = true;
                    break;
                }
            }

            if (!sceneLoaded)
                continue;

            GameObject resolved = null;
            if (!IsZeroTargetGlobalIdString(rec.globalObjectId) &&
                GlobalObjectId.TryParse(rec.globalObjectId, out GlobalObjectId gid))
            {
                GameObject gidObj = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid) as GameObject;
                if (gidObj != null &&
                    !EditorUtility.IsPersistent(gidObj) &&
                    gidObj.scene == matchedScene)
                {
                    resolved = gidObj;
                }
            }

            if (resolved == null)
            {
                if (indexedMapsByScene == null)
                {
                    indexedMapsByScene = new Dictionary<string, Dictionary<string, GameObject>>();
                    plainMapsByScene = new Dictionary<string, Dictionary<string, GameObject>>();
                }

                string sceneId = GetSceneIdentifier(matchedScene);
                if (!indexedMapsByScene.TryGetValue(sceneId, out Dictionary<string, GameObject> byIndexed))
                {
                    BuildSceneTransformMaps(matchedScene, includeGlobalIds: false, out _, out byIndexed, out Dictionary<string, GameObject> byPlain);
                    indexedMapsByScene[sceneId] = byIndexed;
                    plainMapsByScene[sceneId] = byPlain;
                }

                resolved = ResolveFromSceneMaps(rec, null, byIndexed, plainMapsByScene[sceneId]);
            }

            if (resolved == null)
                continue;

            _resolvedByKey[rec.key] = resolved;
            int rootId = resolved.GetInstanceID();
            _excludedInstanceIds.Add(rootId);

            Transform[] children = resolved.GetComponentsInChildren<Transform>(true);
            for (int c = 0; c < children.Length; c++)
            {
                if (children[c] == null || children[c].gameObject == resolved)
                    continue;
                _descendantOfExcludedIds.Add(children[c].gameObject.GetInstanceID());
            }
        }
    }

    private static void OnSceneGUI(SceneView sceneView)
    {
        LoadDatabase();
        if (!_db.highlightInEditor)
            return;

        if (Event.current == null || Event.current.type != EventType.Repaint)
            return;

        EnsureSceneCacheUpToDate();
        if (_resolvedByKey.Count == 0)
            return;

        Color prevColor = Handles.color;
        CompareFunction prevZTest = Handles.zTest;

        try
        {
            Color baseCol = _db.highlightColor;
            Color occludedCol = new Color(baseCol.r, baseCol.g, baseCol.b, 0.25f);
            Color visibleCol = new Color(baseCol.r, baseCol.g, baseCol.b, 1.0f);

            foreach (var kvp in _resolvedByKey)
            {
                GameObject go = kvp.Value;
                if (go == null)
                    continue;

                if (!TryGetObjectBounds(go, out Bounds b))
                    continue;

                Vector3 drawSize = Vector3.Max(b.size, Vector3.one * 0.18f);

                Handles.zTest = CompareFunction.Greater;
                Handles.color = occludedCol;
                Handles.DrawWireCube(b.center, drawSize);

                Handles.zTest = CompareFunction.LessEqual;
                Handles.color = visibleCol;
                Handles.DrawWireCube(b.center, drawSize);

                if (_db.showSceneLabels && sceneView != null && sceneView.camera != null)
                {
                    Vector3 labelWorldPos = b.center + Vector3.up * (drawSize.y * 0.5f + 0.06f);
                    Vector3 toPoint = labelWorldPos - sceneView.camera.transform.position;
                    if (Vector3.Dot(sceneView.camera.transform.forward, toPoint) > 0f)
                    {
                        GUIStyle labelStyle = GetSceneLabelStyle(visibleCol);
                        Handles.Label(labelWorldPos, $"[WebGL OFF] {go.name}", labelStyle);
                    }
                }
            }
        }
        finally
        {
            Handles.color = prevColor;
            Handles.zTest = prevZTest;
        }
    }

    private static void OnHierarchyWindowItemGUI(int instanceID, Rect selectionRect)
    {
        LoadDatabase();
        if (!_db.highlightInEditor)
            return;

        if (Event.current == null || Event.current.type != EventType.Repaint)
            return;

        EnsureSceneCacheUpToDate();

        if (_excludedInstanceIds.Contains(instanceID))
        {
            Color c = _db.highlightColor;
            EditorGUI.DrawRect(selectionRect, new Color(c.r, c.g, c.b, 0.18f));

            const float pillWidth = 74f;
            Rect pillRect = new Rect(selectionRect.xMax - pillWidth - 4f, selectionRect.y + 1f, pillWidth, selectionRect.height - 2f);
            EditorGUI.DrawRect(pillRect, new Color(c.r, c.g, c.b, 0.85f));
            GUI.Label(pillRect, "WebGL OFF", GetHierarchyBadgeStyle());
        }
        else if (_descendantOfExcludedIds.Contains(instanceID))
        {
            Color c = _db.highlightColor;
            EditorGUI.DrawRect(selectionRect, new Color(c.r, c.g, c.b, 0.06f));

            const float hintWidth = 96f;
            Rect hintRect = new Rect(selectionRect.xMax - hintWidth - 4f, selectionRect.y, hintWidth, selectionRect.height);
            GUI.Label(hintRect, "(parent WebGL OFF)", GetHierarchyChildHintStyle());
        }
    }

    private static bool TryGetObjectBounds(GameObject go, out Bounds bounds)
    {
        bounds = default;
        if (go == null)
            return false;

        bool hasBounds = false;

        Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || r.bounds.size.sqrMagnitude <= 0.00001f)
                continue;

            if (!hasBounds)
            {
                bounds = r.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }
        }

        if (hasBounds)
            return true;

        Collider[] colliders = go.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider col = colliders[i];
            if (col == null || col.bounds.size.sqrMagnitude <= 0.00001f)
                continue;

            if (!hasBounds)
            {
                bounds = col.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(col.bounds);
            }
        }

        if (hasBounds)
            return true;

        RectTransform rt = go.GetComponent<RectTransform>();
        if (rt != null)
        {
            Vector3[] corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            bounds = new Bounds(corners[0], Vector3.zero);
            for (int c = 1; c < 4; c++)
            {
                bounds.Encapsulate(corners[c]);
            }
            return true;
        }

        bounds = new Bounds(go.transform.position, Vector3.one * 0.35f);
        return true;
    }

    // ========================================================================
    // Shared Scene Mapping Helpers
    // ========================================================================

    private static string GetSceneIdentifier(Scene scene)
    {
        if (!string.IsNullOrEmpty(scene.path))
            return scene.path;
        return scene.name ?? string.Empty;
    }

    private static bool SceneMatchesRecord(Scene scene, string recordScenePath)
    {
        if (string.IsNullOrEmpty(recordScenePath))
            return false;

        if (!string.IsNullOrEmpty(scene.path) &&
            string.Equals(scene.path, recordScenePath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string recFileName = Path.GetFileNameWithoutExtension(recordScenePath);
        return !string.IsNullOrEmpty(scene.name) &&
               string.Equals(scene.name, recFileName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsZeroTargetGlobalIdString(string globalIdStr)
    {
        if (string.IsNullOrEmpty(globalIdStr))
            return true;

        if (GlobalObjectId.TryParse(globalIdStr, out GlobalObjectId gid))
        {
            return gid.identifierType == 0 || gid.targetObjectId == 0;
        }
        return true;
    }

    private static string GetHierarchyPath(Transform tr, bool includeSiblingIndices)
    {
        List<string> parts = new List<string>();
        Transform current = tr;
        while (current != null)
        {
            parts.Add(includeSiblingIndices ? $"{current.name}[{current.GetSiblingIndex()}]" : current.name);
            current = current.parent;
        }
        parts.Reverse();
        return string.Join("/", parts);
    }

    private static void BuildSceneTransformMaps(
        Scene scene,
        bool includeGlobalIds,
        out Dictionary<string, GameObject> byGlobalId,
        out Dictionary<string, GameObject> byIndexedPath,
        out Dictionary<string, GameObject> byPlainPath)
    {
        byGlobalId = includeGlobalIds ? new Dictionary<string, GameObject>() : null;
        byIndexedPath = new Dictionary<string, GameObject>();
        byPlainPath = new Dictionary<string, GameObject>();

        GameObject[] roots = scene.GetRootGameObjects();
        for (int r = 0; r < roots.Length; r++)
        {
            if (roots[r] == null)
                continue;

            Transform[] transforms = roots[r].GetComponentsInChildren<Transform>(true);
            for (int t = 0; t < transforms.Length; t++)
            {
                Transform tr = transforms[t];
                if (tr == null)
                    continue;

                GameObject go = tr.gameObject;
                if (includeGlobalIds)
                {
                    GlobalObjectId gid = GlobalObjectId.GetGlobalObjectIdSlow(go);
                    if (gid.identifierType != 0 && gid.targetObjectId != 0)
                    {
                        byGlobalId[gid.ToString()] = go;
                    }
                }

                string indexedPath = GetHierarchyPath(tr, includeSiblingIndices: true);
                byIndexedPath[indexedPath] = go;

                string plainPath = GetHierarchyPath(tr, includeSiblingIndices: false);
                if (!byPlainPath.ContainsKey(plainPath))
                {
                    byPlainPath[plainPath] = go;
                }
            }
        }
    }

    private static GameObject ResolveFromSceneMaps(
        ExcludedObjectRecord rec,
        Dictionary<string, GameObject> byGlobalId,
        Dictionary<string, GameObject> byIndexedPath,
        Dictionary<string, GameObject> byPlainPath)
    {
        if (rec == null)
            return null;

        if (byGlobalId != null &&
            !IsZeroTargetGlobalIdString(rec.globalObjectId) &&
            byGlobalId.TryGetValue(rec.globalObjectId, out GameObject gidMatch))
        {
            return gidMatch;
        }

        if (byIndexedPath != null &&
            !string.IsNullOrEmpty(rec.indexedHierarchyPath) &&
            byIndexedPath.TryGetValue(rec.indexedHierarchyPath, out GameObject indexedMatch))
        {
            return indexedMatch;
        }

        if (byPlainPath != null &&
            !string.IsNullOrEmpty(rec.hierarchyPath) &&
            byPlainPath.TryGetValue(rec.hierarchyPath, out GameObject plainMatch))
        {
            return plainMatch;
        }

        return null;
    }

    // ========================================================================
    // GUI Styles & Repainting
    // ========================================================================

    private static GUIStyle GetSceneLabelStyle(Color accent)
    {
        if (_sceneLabelStyle == null)
        {
            _sceneLabelStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter
            };
        }
        _sceneLabelStyle.normal.textColor = Color.Lerp(accent, Color.white, 0.35f);
        return _sceneLabelStyle;
    }

    private static GUIStyle GetHierarchyBadgeStyle()
    {
        if (_hierarchyBadgeStyle == null)
        {
            _hierarchyBadgeStyle = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 9
            };
            _hierarchyBadgeStyle.normal.textColor = Color.white;
        }
        return _hierarchyBadgeStyle;
    }

    private static GUIStyle GetHierarchyChildHintStyle()
    {
        if (_hierarchyChildHintStyle == null)
        {
            _hierarchyChildHintStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleRight,
                fontSize = 9
            };
            _hierarchyChildHintStyle.normal.textColor = new Color(0.85f, 0.65f, 0.55f, 0.75f);
        }
        return _hierarchyChildHintStyle;
    }

    private static void RepaintAllViews()
    {
        SceneView.RepaintAll();
        EditorApplication.RepaintHierarchyWindow();
        RepaintOpenWindows();
    }

    private static void RepaintOpenWindows()
    {
        WebGLBuildDisablerTool[] windows = Resources.FindObjectsOfTypeAll<WebGLBuildDisablerTool>();
        for (int i = 0; i < windows.Length; i++)
        {
            if (windows[i] != null)
            {
                windows[i].Repaint();
            }
        }
    }

    // ========================================================================
    // Editor Window UI
    // ========================================================================

    private void OnGUI()
    {
        LoadDatabase();
        EnsureSceneCacheUpToDate();

        EditorGUILayout.Space(6);
        EditorGUILayout.HelpBox(
            "Selected objects stay untouched in the Editor and are only disabled automatically inside WebGL builds.",
            MessageType.Info);

        EditorGUILayout.Space(4);
        DrawSelectionActionsSection();

        EditorGUILayout.Space(4);
        DrawHighlightAndBuildSettingsSection();

        EditorGUILayout.Space(4);
        DrawExclusionListSection();
    }

    private void DrawSelectionActionsSection()
    {
        List<GameObject> selected = GetSelectedValidSceneObjects();
        int toAddCount = 0;
        int toRemoveCount = 0;

        for (int i = 0; i < selected.Count; i++)
        {
            if (FindRecordForGameObject(selected[i]) != null)
                toRemoveCount++;
            else
                toAddCount++;
        }

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Scene Selection Actions", EditorStyles.boldLabel);

        if (selected.Count == 0)
        {
            EditorGUILayout.LabelField("Select one or more objects in the Hierarchy or Scene View.", EditorStyles.miniLabel);
        }
        else
        {
            EditorGUILayout.LabelField(
                $"Selected: {selected.Count} object(s)  |  New to exclude: {toAddCount}  |  Already in list: {toRemoveCount}",
                EditorStyles.miniLabel);
        }

        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(toAddCount == 0))
        {
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(1f, 0.72f, 0.58f);
            if (GUILayout.Button($"+ Add Selected to WebGL Disable List ({toAddCount})", GUILayout.Height(28f)))
            {
                AddSelectedObjectsToExclusionList();
            }
            GUI.backgroundColor = prevBg;
        }

        using (new EditorGUI.DisabledScope(toRemoveCount == 0))
        {
            if (GUILayout.Button($"- Remove Selected ({toRemoveCount})", GUILayout.Height(28f), GUILayout.Width(170f)))
            {
                RemoveSelectedObjectsFromExclusionList();
            }
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(2);
        if (GUILayout.Button("Select All Excluded in Active Scene"))
        {
            SelectAllExcludedInActiveScene();
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawHighlightAndBuildSettingsSection()
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Highlighting & WebGL Build Behavior", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        bool newHighlight = EditorGUILayout.ToggleLeft("Highlight Excluded Objects (Scene View + Hierarchy)", _db.highlightInEditor);
        bool newLabels = _db.showSceneLabels;
        Color newColor = _db.highlightColor;

        if (newHighlight)
        {
            EditorGUI.indentLevel++;
            newColor = EditorGUILayout.ColorField("Highlight Color", _db.highlightColor);
            newLabels = EditorGUILayout.ToggleLeft("Show 3D [WebGL OFF] Scene Labels", _db.showSceneLabels);
            EditorGUI.indentLevel--;
        }

        bool newEnableWebGL = EditorGUILayout.ToggleLeft("Enable Auto-Disable When Building to WebGL", _db.enableInWebGLBuild);

        if (EditorGUI.EndChangeCheck())
        {
            _db.highlightInEditor = newHighlight;
            _db.highlightColor = newColor;
            _db.showSceneLabels = newLabels;
            _db.enableInWebGLBuild = newEnableWebGL;
            SaveDatabase();
            RepaintAllViews();
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawExclusionListSection()
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField($"Excluded Objects ({_recordsByKey.Count})", EditorStyles.boldLabel);
        _currentSceneOnly = EditorGUILayout.ToggleLeft("Current Scene Only", _currentSceneOnly, GUILayout.Width(135f));
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Filter", GUILayout.Width(40f));
        _searchFilter = EditorGUILayout.TextField(_searchFilter);
        if (!string.IsNullOrEmpty(_searchFilter) && GUILayout.Button("Clear", GUILayout.Width(50f)))
        {
            _searchFilter = string.Empty;
            GUI.FocusControl(null);
        }
        EditorGUILayout.EndHorizontal();

        Scene activeScene = SceneManager.GetActiveScene();
        List<ExcludedObjectRecord> displayList = new List<ExcludedObjectRecord>(_recordsByKey.Values);
        displayList.Sort((a, b) =>
        {
            int sceneCmp = string.Compare(a.scenePath, b.scenePath, StringComparison.OrdinalIgnoreCase);
            return sceneCmp != 0 ? sceneCmp : string.Compare(a.objectName, b.objectName, StringComparison.OrdinalIgnoreCase);
        });

        _listScrollPos = EditorGUILayout.BeginScrollView(_listScrollPos, GUILayout.ExpandHeight(true));
        int shownCount = 0;

        for (int i = 0; i < displayList.Count; i++)
        {
            ExcludedObjectRecord rec = displayList[i];
            if (rec == null)
                continue;

            if (_currentSceneOnly && !SceneMatchesRecord(activeScene, rec.scenePath))
                continue;

            if (!string.IsNullOrEmpty(_searchFilter))
            {
                bool matchesName = !string.IsNullOrEmpty(rec.objectName) && rec.objectName.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;
                bool matchesPath = !string.IsNullOrEmpty(rec.hierarchyPath) && rec.hierarchyPath.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;
                bool matchesScene = !string.IsNullOrEmpty(rec.scenePath) && rec.scenePath.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!matchesName && !matchesPath && !matchesScene)
                    continue;
            }

            shownCount++;
            bool isResolved = _resolvedByKey.TryGetValue(rec.key, out GameObject resolvedGo) && resolvedGo != null;
            bool isSceneLoaded = IsRecordSceneLoaded(rec.scenePath);
            string statusLabel = isResolved ? "Loaded" : (isSceneLoaded ? "Missing" : "Unloaded");
            string sceneShortName = Path.GetFileNameWithoutExtension(rec.scenePath);

            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);

            Color statusColor = isResolved
                ? new Color(0.55f, 0.92f, 0.55f)
                : (isSceneLoaded ? new Color(1f, 0.45f, 0.45f) : new Color(0.75f, 0.75f, 0.75f));
            Color prevContentColor = GUI.contentColor;
            GUI.contentColor = statusColor;
            GUILayout.Label(statusLabel, EditorStyles.miniBoldLabel, GUILayout.Width(62f));
            GUI.contentColor = prevContentColor;

            string displayName = isResolved ? resolvedGo.name : (string.IsNullOrEmpty(rec.objectName) ? "(Unnamed)" : rec.objectName);
            GUIContent nameContent = new GUIContent(
                $"{displayName}  [{sceneShortName}]",
                $"Scene: {rec.scenePath}\nPath: {rec.hierarchyPath}");
            EditorGUILayout.LabelField(nameContent, GUILayout.ExpandWidth(true));

            using (new EditorGUI.DisabledScope(!isResolved))
            {
                if (GUILayout.Button("Select", GUILayout.Width(54f)))
                {
                    Selection.activeGameObject = resolvedGo;
                    EditorGUIUtility.PingObject(resolvedGo);
                    SceneView.lastActiveSceneView?.FrameSelected();
                }
            }

            if (GUILayout.Button("Remove", GUILayout.Width(64f)))
            {
                _recordsByKey.Remove(rec.key);
                SaveDatabase();
                RepaintAllViews();
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.EndHorizontal();
        }

        if (shownCount == 0)
        {
            EditorGUILayout.LabelField("No excluded objects match the current filter.", EditorStyles.centeredGreyMiniLabel);
        }

        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space(2);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Prune Missing in Open Scenes"))
        {
            PruneMissingInOpenScenes();
        }
        if (GUILayout.Button("Clear Current Scene Exclusions"))
        {
            ClearCurrentSceneExclusions();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();
    }

    private static bool IsRecordSceneLoaded(string scenePath)
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.IsValid() && s.isLoaded && SceneMatchesRecord(s, scenePath))
                return true;
        }
        return false;
    }

    private static void SelectAllExcludedInActiveScene()
    {
        EnsureSceneCacheUpToDate();
        Scene activeScene = SceneManager.GetActiveScene();
        List<UnityEngine.Object> toSelect = new List<UnityEngine.Object>();

        foreach (var kvp in _resolvedByKey)
        {
            if (kvp.Value != null && kvp.Value.scene == activeScene)
            {
                toSelect.Add(kvp.Value);
            }
        }

        if (toSelect.Count > 0)
        {
            Selection.objects = toSelect.ToArray();
            EditorGUIUtility.PingObject(toSelect[0]);
        }
    }

    private static void PruneMissingInOpenScenes()
    {
        EnsureSceneCacheUpToDate();
        List<string> toRemove = new List<string>();

        foreach (var kvp in _recordsByKey)
        {
            ExcludedObjectRecord rec = kvp.Value;
            if (rec == null)
                continue;

            if (IsRecordSceneLoaded(rec.scenePath) &&
                (!_resolvedByKey.TryGetValue(rec.key, out GameObject go) || go == null))
            {
                toRemove.Add(rec.key);
            }
        }

        if (toRemove.Count == 0)
            return;

        for (int i = 0; i < toRemove.Count; i++)
        {
            _recordsByKey.Remove(toRemove[i]);
        }

        SaveDatabase();
        RepaintAllViews();
        Debug.Log($"[WebGLBuildDisablerTool] Pruned {toRemove.Count} missing exclusion record(s) in open scenes.");
    }

    private static void ClearCurrentSceneExclusions()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() || !activeScene.isLoaded)
            return;

        List<string> keysInScene = new List<string>();
        foreach (var kvp in _recordsByKey)
        {
            if (kvp.Value != null && SceneMatchesRecord(activeScene, kvp.Value.scenePath))
            {
                keysInScene.Add(kvp.Key);
            }
        }

        if (keysInScene.Count == 0)
            return;

        if (!EditorUtility.DisplayDialog(
                "Clear Scene WebGL Exclusions",
                $"Remove all {keysInScene.Count} WebGL exclusion(s) for scene '{activeScene.name}'?",
                "Clear",
                "Cancel"))
        {
            return;
        }

        for (int i = 0; i < keysInScene.Count; i++)
        {
            _recordsByKey.Remove(keysInScene[i]);
        }

        SaveDatabase();
        RepaintAllViews();
    }
}
