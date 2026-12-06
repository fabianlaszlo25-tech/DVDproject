using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// System 1, System 2, System 4 & System 5:
/// Manages picking up the Remote or Towel, entering/exiting First-Person TV Focus Mode,
/// projecting the Remote cursor as a 3D sphere INSIDE the TV RenderTexture (captured by renderCamera),
/// hovering the actual 3D Towel model OUTSIDE on the TV glass in 3D world space when cleaning,
/// handling all 5 Remote tiers (Base, Mitosis, Grab & Shake, Pinball Bumpers, Ultimate),
/// and wiping screen dust with the Towel.
/// </summary>
public class TVFocusController : MonoBehaviour
{
    public static TVFocusController Instance { get; private set; }

    public enum HeldTool
    {
        None = 0,
        Remote = 1,
        Towel = 2,
        Hammer = 3
    }

    [Header("Core References")]
    public GridCrawlerController playerController;
    public SmoothCameraFollow smoothCamera;
    public DVDLogoBouncer bouncer;
    public UpgradeManager upgradeManager;
    public TVScreenCleaner screenCleaner;
    public Renderer tvScreenRenderer;
    public Collider tvScreenCollider;

    [Header("Desk & Room Tool Interactables")]
    public InteractableObject remoteInteractable;
    public InteractableObject towelInteractable;
    public InteractableObject hammerInteractable;

    [Header("Camera Focus Framing (~85-90% Viewport Fill)")]
    [Tooltip("When true, picking up/putting down the Remote or Towel never moves, rotates, or zooms the camera (used in 07Arcade).")]
    public bool lockCameraInPlace = false;
    [Tooltip("Distance in front of the TV screen center where the camera positions itself during Focus Mode.")]
    public float focusDistanceFromScreen = 1.45f;
    [Tooltip("Target fraction of the viewport filled by the TV screen (0.85 to 0.90).")]
    [Range(0.75f, 0.95f)]
    public float targetViewportFill = 0.88f;

    [Header("In-Screen 3D Remote Cursor & Hitbox Settings (Captured by TV Camera)")]
    [Tooltip("Optional custom 3D object/prefab for the in-screen Remote cursor sphere. Auto-created inside DVDSetup/Camera if empty.")]
    public Transform screenReticleTransform;
    [Tooltip("Diameter of the 3D cursor sphere inside the TV ortho camera space when holding the Remote (40% smaller).")]
    public float remoteReticleOrthoSize = 0.25f;
    public Color remoteReticleColor = new Color(1f, 0.92f, 0.28f, 1f);
    [Tooltip("Extra clickable padding (in ortho units) around the DVD logo collider for forgiving direct hits.")]
    public float logoHitboxPadding = 0.25f;

    [Header("3D Hovering Towel Settings (Outside Screen on TV Glass)")]
    [Tooltip("Optional custom 3D towel model/prefab to hover on the TV glass. If empty, clones the desk towel model automatically.")]
    public GameObject towelHoverModelOverride;
    [Tooltip("Distance (in meters) in front of the TV screen glass where the 3D towel hovers.")]
    public float towelHoverSurfaceOffset = 0.032f;
    [Tooltip("How much closer (in meters) the towel presses into the glass while holding Left-Click to wipe.")]
    public float towelPressDepthOffset = -0.014f;
    [Tooltip("Scale of the hovering 3D towel model while cleaning the TV.")]
    public Vector3 towelHoverScale = new Vector3(0.85f, 0.85f, 0.85f);
    [Tooltip("Euler rotation offset so the flat broad side of the towel faces flush against the TV screen.")]
    public Vector3 towelHoverRotationOffset = new Vector3(0f, 0f, 0f);
    [Tooltip("How much the 3D towel tilts/sways dynamically as you scrub across the screen.")]
    public float towelScrubTiltAmount = 18f;
    [Tooltip("Smoothing speed for the hovering 3D towel position and scrubbing tilt.")]
    public float towelHoverFollowSpeed = 28f;

    [Header("Pinball Bumpers Settings (Tier 4 & Ultimate Remote)")]
    [Tooltip("Optional custom 3D prefab for spawned bumpers inside the TV screen. Defaults to a glowing 3D sphere if empty.")]
    public GameObject customBumperPrefab;
    [Tooltip("Radius of spawned pinball bumpers inside the TV ortho camera space.")]
    public float bumperOrthoRadius = 0.42f;
    [Tooltip("Maximum number of active bumpers on screen at once (FIFO despawn).")]
    public int maxActiveBumpers = 5;
    public Color bumperColor = new Color(0.2f, 0.95f, 1f, 1f);

    [Header("Ultimate Remote Options")]
    [Tooltip("By default false (Ultimate Remote combines Base + Mitosis + Bumpers). Enable if you also want Ultimate Remote to grab & shake on hold.")]
    public bool ultimateIncludesGrabShake = false;

    [Header("3D Hovering Hammer Settings (Top of TV Strike)")]
    [Tooltip("Optional custom 3D hammer model/prefab. If empty, clones the desk hammer model automatically.")]
    public GameObject hammerHoverModelOverride;
    [Tooltip("Height (in meters) above the top of the TV casing where the hammer hovers ready to strike.")]
    public float hammerHoverHeightAboveTV = 0.28f;
    [Tooltip("Scale of the hovering 3D hammer model while hitting the TV.")]
    public Vector3 hammerHoverScale = new Vector3(1.0f, 1.0f, 1.0f);
    [Tooltip("Additional Euler rotation offset for fine-tuning the hovering hammer pose.")]
    public Vector3 hammerHoverRotationOffset = Vector3.zero;
    [Tooltip("Speed at which the hovering 3D hammer tracks horizontally across the top of the TV.")]
    public float hammerHoverFollowSpeed = 24f;

    [Header("UI Hover Prompts")]
    public string useTvText = "Use TV";
    public string pickUpRemoteText = "Remote Upgrades";
    public string putDownRemoteText = "[Click] Step Back from TV";
    public string pickUpTowelText = "Pick Up Towel";
    public string putDownTowelText = "[Click] Put Down Towel";
    public string pickUpHammerText = "Pick Up Hammer";
    public string putDownHammerText = "[Click] Put Down Hammer";
    public string hitTvWithHammerText = "[Click] Hit Top of TV";

    [Header("Audio")]
    public AudioSource focusAudioSource;
    public AudioClip pickUpSound;
    public AudioClip putDownSound;
    public AudioClip bumperSpawnSound;
    public AudioClip bumperPingSound;
    public AudioClip grabStartSound;
    public AudioClip grabShakeTickSound;
    public AudioClip grabReleaseSound;

    public HeldTool CurrentTool { get; private set; } = HeldTool.None;
    public bool IsInFocusMode => CurrentTool != HeldTool.None;
    public bool IsHoldingRemote => CurrentTool == HeldTool.Remote;

    private Renderer screenReticleRenderer;
    private Transform towelHoverTransform;
    private Vector3 lastTowelWorldPos;
    private Vector2 smoothedTowelScrubVel;
    private Transform hammerHoverTransform;
    private Transform hammerSwingPivot;
    private Coroutine hammerSwingCoroutine;
    private bool isHammerSwinging = false;
    private float hammerSwingPitchAdd = 0f;
    private Vector3 hammerSwingOffsetAdd = Vector3.zero;
    private bool isCursorOnScreen = false;
    private Vector2 prevWipeUV = new Vector2(-1f, -1f);
    private DVDLogoBouncer grabbedLogo = null;
    private Vector2 grabCenterOffset = Vector2.zero;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        AutoResolveReferences();

        // Migrate legacy flat towelHoverRotationOffset (-90, 0, 0) to upright (0, 0, 0)
        if (Mathf.Approximately(towelHoverRotationOffset.x, -90f) &&
            Mathf.Approximately(towelHoverRotationOffset.y, 0f) &&
            Mathf.Approximately(towelHoverRotationOffset.z, 0f))
        {
            towelHoverRotationOffset = Vector3.zero;
        }

        EnsureScreenReticle();
        EnsureHoverTowelModel();
        EnsureHoverHammerModel();
        EnsureMinigameController();
        SetScreenReticleVisible(false);
        SetHoverTowelVisible(false);
        SetHoverHammerVisible(false);

        if (tvScreenCollider != null)
        {
            tvScreenCollider.enabled = false;
        }
    }

    private void EnsureMinigameController()
    {
        if (TVMinigameController.Instance == null)
        {
            TVMinigameController existing = GetComponent<TVMinigameController>();
            if (existing == null) existing = FindObjectOfType<TVMinigameController>(true);
            if (existing == null)
            {
                existing = gameObject.AddComponent<TVMinigameController>();
            }
            existing.mainBouncer = bouncer;
            if (bouncer != null) existing.orthoCamera = bouncer.RenderCamera;
        }
    }

    private void AutoResolveReferences()
    {
        if (playerController == null) playerController = FindObjectOfType<GridCrawlerController>();
        if (smoothCamera == null) smoothCamera = FindObjectOfType<SmoothCameraFollow>();
        if (bouncer == null) bouncer = FindObjectOfType<DVDLogoBouncer>();
        if (upgradeManager == null) upgradeManager = FindObjectOfType<UpgradeManager>();
        if (screenCleaner == null) screenCleaner = FindObjectOfType<TVScreenCleaner>();

        if (tvScreenRenderer == null)
        {
            GameObject screenObj = GameObject.Find("DVDSetup/Televisor_80/screen");
            if (screenObj != null) tvScreenRenderer = screenObj.GetComponent<Renderer>();
        }

        if (tvScreenCollider == null && tvScreenRenderer != null)
        {
            tvScreenCollider = tvScreenRenderer.GetComponent<Collider>();
            if (tvScreenCollider == null)
            {
                MeshCollider mc = tvScreenRenderer.gameObject.AddComponent<MeshCollider>();
                tvScreenCollider = mc;
            }
        }

        ResolveAndWireDeskHammer();
        EnsureTVCasingFocusTrigger();
    }

    private void ResolveAndWireDeskHammer()
    {
        GameObject hammerObj = hammerInteractable != null ? hammerInteractable.gameObject : null;
        if (hammerObj == null)
        {
            string activeScene = gameObject.scene.name;
            Transform[] allTransforms = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null || (!string.IsNullOrEmpty(activeScene) && t.gameObject.scene.name != activeScene)) continue;
                if (string.Equals(t.name, "hammer", System.StringComparison.OrdinalIgnoreCase))
                {
                    hammerObj = t.gameObject;
                    break;
                }
            }
        }

        if (hammerObj == null) return;

        // Respect already-baked colliders in the scene; only add a fallback BoxCollider if no collider exists on root or children.
        if (hammerObj.GetComponentInChildren<Collider>(true) == null)
        {
            BoxCollider box = hammerObj.AddComponent<BoxCollider>();
            MeshFilter mf = hammerObj.GetComponentInChildren<MeshFilter>(true);
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds mb = mf.sharedMesh.bounds;
                box.center = mb.center;
                box.size = mb.size * 1.05f;
            }
            else
            {
                box.size = new Vector3(0.3616f, 0.0364f, 0.1631f);
            }
        }

        if (hammerInteractable == null)
        {
            hammerInteractable = hammerObj.GetComponent<InteractableObject>();
            if (hammerInteractable == null)
            {
                hammerInteractable = hammerObj.AddComponent<InteractableObject>();
            }
        }

        hammerInteractable.hoverText = string.IsNullOrEmpty(pickUpHammerText) ? "Pick Up Hammer" : pickUpHammerText;
        hammerInteractable.onClick = new UnityEngine.Events.UnityEvent();
        hammerInteractable.onClick.AddListener(PickUpHammer);

        bool allowHammer = !(TutorialManager.IsTutorialActive && TutorialManager.Instance != null &&
                             !TutorialManager.Instance.CanUseToolInTutorial(HeldTool.Hammer));
        hammerInteractable.enabled = allowHammer;
        Collider[] hammerCols = hammerInteractable.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < hammerCols.Length; i++)
        {
            if (hammerCols[i] != null) hammerCols[i].enabled = allowHammer;
        }
    }

    private void EnsureTVCasingFocusTrigger()
    {
        Transform casing = GetTVCasingTransform();
        if (casing == null) return;

        InteractableObject io = casing.GetComponent<InteractableObject>();
        if (io == null) io = casing.gameObject.AddComponent<InteractableObject>();

        bool isDespairVerdict = RunSaveManager.HasInstance &&
            RunSaveManager.Instance.finalPhoneEncounterDone &&
            !RunSaveManager.Instance.isFinalVerdictHopeful;

        if (!isDespairVerdict)
        {
            io.hoverText = string.IsNullOrEmpty(useTvText) ? "Use TV" : useTvText;
        }
        io.onClick = new UnityEngine.Events.UnityEvent();
        io.onClick.AddListener(FocusOnTV);

        if (TutorialManager.IsTutorialActive && TutorialManager.Instance != null &&
            !TutorialManager.Instance.CanUseToolInTutorial(HeldTool.Remote))
        {
            io.enabled = false;
        }
    }

    public Transform GetTVCasingTransform()
    {
        if (TVScreenHazard.Instance != null && TVScreenHazard.Instance.tvCasingTransform != null)
            return TVScreenHazard.Instance.tvCasingTransform;
        if (tvScreenRenderer != null && tvScreenRenderer.transform.parent != null)
            return tvScreenRenderer.transform.parent;
        GameObject tvObj = GameObject.Find("DVDSetup/Televisor_80");
        return tvObj != null ? tvObj.transform : null;
    }

    public Bounds GetTVBodyBounds()
    {
        Bounds b = default;
        bool hasAny = false;

        Transform casing = GetTVCasingTransform();
        if (casing != null)
        {
            Renderer[] rends = casing.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null || !rends[i].enabled) continue;
                if (!hasAny) { b = rends[i].bounds; hasAny = true; }
                else b.Encapsulate(rends[i].bounds);
            }
        }

        if (tvScreenRenderer != null)
        {
            if (!hasAny) { b = tvScreenRenderer.bounds; hasAny = true; }
            else b.Encapsulate(tvScreenRenderer.bounds);
        }

        if (!hasAny)
        {
            b = new Bounds(transform.position, new Vector3(0.9f, 0.7f, 0.6f));
        }
        return b;
    }

    /// <summary>
    /// Creates the 3D cursor sphere directly inside the TV renderCamera's hierarchy
    /// so it streams into the SCREENTRANSFER RenderTexture alongside the DVD logo when holding the Remote.
    /// </summary>
    private void EnsureScreenReticle()
    {
        Camera orthoCam = bouncer != null ? bouncer.RenderCamera : null;

        if (screenReticleTransform != null)
        {
            if (orthoCam != null && screenReticleTransform.parent != orthoCam.transform)
            {
                screenReticleTransform.SetParent(orthoCam.transform, false);
            }
            screenReticleRenderer = screenReticleTransform.GetComponentInChildren<Renderer>();
            return;
        }

        if (orthoCam != null)
        {
            Transform existing = orthoCam.transform.Find("TVScreen3DReticle_InScreen");
            if (existing != null)
            {
                screenReticleTransform = existing;
                screenReticleRenderer = existing.GetComponent<Renderer>();
                return;
            }
        }

        // Clean up any legacy outside-screen reticle if present
        Transform oldExternal = transform.Find("TVScreen3DReticle");
        if (oldExternal != null)
        {
            Destroy(oldExternal.gameObject);
        }

        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "TVScreen3DReticle_InScreen";
        Collider col = sphere.GetComponent<Collider>();
        if (col != null) Destroy(col);

        if (orthoCam != null)
        {
            sphere.transform.SetParent(orthoCam.transform, false);
        }
        else
        {
            sphere.transform.SetParent(transform, false);
        }

        if (bouncer != null)
        {
            sphere.layer = bouncer.gameObject.layer;
        }

        sphere.transform.localScale = Vector3.one * remoteReticleOrthoSize;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Standard");

        Material mat = new Material(shader);
        mat.SetFloat("_Surface", 1f); // Transparent
        mat.SetFloat("_Blend", 0f); // Alpha blend
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        mat.color = remoteReticleColor;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", remoteReticleColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", remoteReticleColor);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.85f);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", remoteReticleColor * 1.4f);
        }

        screenReticleRenderer = sphere.GetComponent<Renderer>();
        if (screenReticleRenderer != null)
        {
            screenReticleRenderer.material = mat;
            screenReticleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            screenReticleRenderer.receiveShadows = false;
        }

        screenReticleTransform = sphere.transform;
        UpdateScreenReticleVisuals();
    }

    /// <summary>
    /// Adjusts the in-screen 3D reticle cursor size and transparency:
    /// - 40% smaller everywhere.
    /// - 100% opacity in modes where you click the logo/bumpers (Stock, Mitosis, Grab, Bumpers, Omni).
    /// - 30% transparency in other minigames (Fish Frenzy, Block Blast, Dino, Pong, Suika, Tower).
    /// </summary>
    public void UpdateScreenReticleVisuals()
    {
        if (screenReticleTransform == null) return;
        screenReticleTransform.localScale = Vector3.one * remoteReticleOrthoSize;

        if (screenReticleRenderer == null)
        {
            screenReticleRenderer = screenReticleTransform.GetComponentInChildren<Renderer>();
        }
        if (screenReticleRenderer == null) return;

        int activeTier = upgradeManager != null ? upgradeManager.ActiveRemoteTier : 0;
        bool isOmni = upgradeManager != null ? upgradeManager.IsCurrentRemoteOmni : (activeTier == 13);

        bool isDirectClickMode = (activeTier == 0 || activeTier == 1 || activeTier == 2 || activeTier == 3 || isOmni);
        float targetAlpha = isDirectClickMode ? 1.0f : 0.30f;

        Material mat = Application.isPlaying ? screenReticleRenderer.material : screenReticleRenderer.sharedMaterial;
        if (mat != null)
        {
            Color c = remoteReticleColor;
            c.a = targetAlpha;
            mat.color = c;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor("_EmissionColor", c * (isDirectClickMode ? 1.4f : 0.45f));
            }
        }
    }

    /// <summary>
    /// Creates the 3D hovering towel model in 3D room world space (NOT inside the TV RenderTexture)
    /// so when the player holds the towel, the actual 3D towel hovers over the TV glass as they wipe.
    /// </summary>
    private void EnsureHoverTowelModel()
    {
        if (towelHoverTransform != null) return;

        Transform existing = transform.Find("HoveringTowelCursor_3D");
        if (existing != null)
        {
            towelHoverTransform = existing;
            return;
        }

        GameObject rootHolder = new GameObject("HoveringTowelCursor_3D");
        rootHolder.transform.SetParent(transform, false);
        rootHolder.transform.localScale = towelHoverScale;

        GameObject sourceVisual = towelHoverModelOverride;
        if (sourceVisual == null && towelInteractable != null)
        {
            Transform tvChild = towelInteractable.transform.Find("TowelVisual");
            sourceVisual = tvChild != null ? tvChild.gameObject : towelInteractable.gameObject;
        }

        GameObject visualCopy;
        if (sourceVisual != null)
        {
            visualCopy = Instantiate(sourceVisual, rootHolder.transform);
            visualCopy.name = "TowelMesh";
        }
        else
        {
            visualCopy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visualCopy.name = "TowelMesh";
            visualCopy.transform.SetParent(rootHolder.transform, false);
            visualCopy.transform.localScale = new Vector3(0.24f, 0.04f, 0.18f);
        }

        visualCopy.transform.localPosition = Vector3.zero;
        visualCopy.transform.localRotation = Quaternion.identity;

        // Strip any colliders or InteractableObject scripts from the hovering towel copy so it never blocks screen raycasts
        Collider[] cols = rootHolder.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null) Destroy(cols[i]);
        }
        InteractableObject[] ios = rootHolder.GetComponentsInChildren<InteractableObject>(true);
        for (int i = 0; i < ios.Length; i++)
        {
            if (ios[i] != null) Destroy(ios[i]);
        }

        // Ensure static batching flags are cleared and center the mesh pivot on the holder origin
        Transform[] allTr = rootHolder.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < allTr.Length; i++)
        {
            if (allTr[i] != null)
            {
                allTr[i].gameObject.isStatic = false;
                allTr[i].gameObject.layer = 0; // Default room layer so Main Camera renders it outside the TV screen
            }
        }

        MeshFilter[] mfs = rootHolder.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < mfs.Length; i++)
        {
            if (mfs[i] != null && mfs[i].sharedMesh != null)
            {
                if (mfs[i].sharedMesh.isReadable)
                {
                    Mesh cloneMesh = Instantiate(mfs[i].sharedMesh);
                    mfs[i].mesh = cloneMesh;
                }
                // Center local position relative to mesh bounds so towel is centered on cursor
                Bounds mb = mfs[i].sharedMesh.bounds;
                mfs[i].transform.localPosition = - Vector3.Scale(mb.center, mfs[i].transform.localScale);
            }
        }

        Renderer[] rends = rootHolder.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] != null)
            {
                rends[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        towelHoverTransform = rootHolder.transform;
        towelHoverTransform.gameObject.SetActive(false);
    }

    private void EnsureHoverHammerModel()
    {
        if (hammerHoverTransform != null) return;

        Transform existing = transform.Find("HoveringHammerCursor_3D");
        if (existing != null)
        {
            hammerHoverTransform = existing;
            hammerSwingPivot = existing.Find("HammerSwingPivot");
            if (hammerSwingPivot == null) hammerSwingPivot = existing;
            return;
        }

        ResolveAndWireDeskHammer();

        GameObject rootHolder = new GameObject("HoveringHammerCursor_3D");
        rootHolder.transform.SetParent(transform, false);
        rootHolder.transform.localScale = hammerHoverScale;

        GameObject pivotObj = new GameObject("HammerSwingPivot");
        pivotObj.transform.SetParent(rootHolder.transform, false);
        hammerSwingPivot = pivotObj.transform;

        GameObject sourceVisual = hammerHoverModelOverride;
        if (sourceVisual == null && hammerInteractable != null)
        {
            sourceVisual = hammerInteractable.gameObject;
        }

        GameObject visualCopy;
        if (sourceVisual != null)
        {
            visualCopy = Instantiate(sourceVisual, hammerSwingPivot);
            visualCopy.name = "HammerMesh";
        }
        else
        {
            visualCopy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visualCopy.name = "HammerMesh";
            visualCopy.transform.SetParent(hammerSwingPivot, false);
            visualCopy.transform.localScale = new Vector3(0.08f, 0.14f, 0.34f);
        }

        visualCopy.SetActive(true);
        visualCopy.transform.localPosition = Vector3.zero;
        visualCopy.transform.localRotation = Quaternion.identity;

        Collider[] cols = rootHolder.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++) { if (cols[i] != null) Destroy(cols[i]); }
        InteractableObject[] ios = rootHolder.GetComponentsInChildren<InteractableObject>(true);
        for (int i = 0; i < ios.Length; i++) { if (ios[i] != null) Destroy(ios[i]); }
        Animator[] anims = rootHolder.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < anims.Length; i++) { if (anims[i] != null) Destroy(anims[i]); }

        Transform[] allTr = rootHolder.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < allTr.Length; i++)
        {
            if (allTr[i] != null)
            {
                allTr[i].gameObject.isStatic = false;
                allTr[i].gameObject.layer = 0;
            }
        }

        Renderer[] rends = rootHolder.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] != null)
            {
                rends[i].enabled = true;
                rends[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        AlignHammerVisualInSwingPivot(visualCopy, hammerSwingPivot);

        // Make the held Hammer much larger ONLY while picked up (desk hammer stays at its authored scale)
        rootHolder.transform.localScale = Vector3.one;
        Renderer[] postAlignRends = visualCopy.GetComponentsInChildren<Renderer>(true);
        Bounds postAlignBounds = default;
        bool hasPostAlign = false;
        for (int i = 0; i < postAlignRends.Length; i++)
        {
            if (postAlignRends[i] == null) continue;
            if (!hasPostAlign) { postAlignBounds = postAlignRends[i].bounds; hasPostAlign = true; }
            else postAlignBounds.Encapsulate(postAlignRends[i].bounds);
        }
        float rawMaxDim = hasPostAlign
            ? Mathf.Max(postAlignBounds.size.x, Mathf.Max(postAlignBounds.size.y, postAlignBounds.size.z))
            : 0f;
        const float targetHeldHammerLength = 0.68f;
        float scaleBoost = rawMaxDim > 0.001f
            ? Mathf.Clamp(targetHeldHammerLength / rawMaxDim, 2.3f, 4.8f)
            : 2.6f;
        hammerSwingPivot.localScale = Vector3.one * scaleBoost;
        rootHolder.transform.localScale = hammerHoverScale;

        hammerHoverTransform = rootHolder.transform;
        hammerHoverTransform.gameObject.SetActive(false);
    }

    private static void AlignHammerVisualInSwingPivot(GameObject visualCopy, Transform swingPivot)
    {
        if (visualCopy == null || swingPivot == null) return;

        MeshFilter[] mfs = visualCopy.GetComponentsInChildren<MeshFilter>(true);
        List<Vector3> pts = new List<Vector3>();
        for (int m = 0; m < mfs.Length; m++)
        {
            MeshFilter mf = mfs[m];
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            Vector3[] verts = mf.sharedMesh.vertices;
            int step = Mathf.Max(1, verts.Length / 500);
            for (int v = 0; v < verts.Length; v += step)
            {
                pts.Add(swingPivot.InverseTransformPoint(mf.transform.TransformPoint(verts[v])));
            }
        }

        if (pts.Count < 6)
        {
            visualCopy.transform.localPosition = new Vector3(0f, 0f, 0.14f);
            return;
        }

        Vector3 minP = pts[0];
        Vector3 maxP = pts[0];
        for (int i = 1; i < pts.Count; i++)
        {
            minP = Vector3.Min(minP, pts[i]);
            maxP = Vector3.Max(maxP, pts[i]);
        }

        Vector3 size = maxP - minP;
        int handleAxis = 0;
        if (size.y > size.x && size.y >= size.z) handleAxis = 1;
        else if (size.z > size.x && size.z > size.y) handleAxis = 2;

        float hMin = minP[handleAxis];
        float hMax = maxP[handleAxis];
        float hSpan = Mathf.Max(0.001f, hMax - hMin);

        int o1 = (handleAxis + 1) % 3;
        int o2 = (handleAxis + 2) % 3;

        float lowCrossDiag = MeasureEndCrossSpan(pts, handleAxis, hMin, hMin + hSpan * 0.18f, o1, o2);
        float highCrossDiag = MeasureEndCrossSpan(pts, handleAxis, hMax - hSpan * 0.18f, hMax, o1, o2);

        float headSign = highCrossDiag >= lowCrossDiag ? 1f : -1f;
        Vector3 handleForward = AxisVector(handleAxis, headSign);

        // Inside the head slice, find the head's poll-to-claw strike axis
        float headSliceMin = headSign > 0f ? (hMax - hSpan * 0.24f) : hMin;
        float headSliceMax = headSign > 0f ? hMax : (hMin + hSpan * 0.24f);
        float spanO1 = MeasureSliceAxisSpan(pts, handleAxis, headSliceMin, headSliceMax, o1, out float minO1, out float maxO1);
        float spanO2 = MeasureSliceAxisSpan(pts, handleAxis, headSliceMin, headSliceMax, o2, out float minO2, out float maxO2);

        int strikeAxis = spanO1 >= spanO2 ? o1 : o2;
        float sMin = strikeAxis == o1 ? minO1 : minO2;
        float sMax = strikeAxis == o1 ? maxO1 : maxO2;
        float sSpan = Mathf.Max(0.001f, sMax - sMin);

        // Flat striking poll maintains thickness along handleAxis near its tip; claw tip narrows to a thin chisel edge
        float lowStrikeThick = MeasureSliceAxisSpan(pts, strikeAxis, sMin, sMin + sSpan * 0.12f, handleAxis, out _, out _, restrictOther: handleAxis, otherMin: headSliceMin, otherMax: headSliceMax);
        float highStrikeThick = MeasureSliceAxisSpan(pts, strikeAxis, sMax - sSpan * 0.12f, sMax, handleAxis, out _, out _, restrictOther: handleAxis, otherMin: headSliceMin, otherMax: headSliceMax);
        float strikeDownSign = lowStrikeThick >= highStrikeThick ? -1f : 1f;
        Vector3 strikeDown = AxisVector(strikeAxis, strikeDownSign);

        Quaternion desiredBasis = Quaternion.LookRotation(handleForward, -strikeDown);
        visualCopy.transform.localRotation = Quaternion.Inverse(desiredBasis);

        // Shift grip end near pivot (z ~ -0.05) and head extending forward toward +Z
        Bounds postRot = default;
        bool hasPost = false;
        Renderer[] rList = visualCopy.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rList.Length; i++)
        {
            if (rList[i] == null) continue;
            if (!hasPost) { postRot = rList[i].bounds; hasPost = true; }
            else postRot.Encapsulate(rList[i].bounds);
        }
        if (hasPost)
        {
            Vector3 localCenter = swingPivot.InverseTransformPoint(postRot.center);
            Vector3 extents = postRot.extents;
            // Put grip slightly near Z = -0.04 so head extends forward to ~Z = +size.z * 0.85
            visualCopy.transform.localPosition = new Vector3(-localCenter.x, -localCenter.y + extents.y * 0.15f, -localCenter.z + extents.z * 0.42f);
        }
    }

    private static Vector3 AxisVector(int axis, float sign)
    {
        if (axis == 0) return new Vector3(sign, 0f, 0f);
        if (axis == 1) return new Vector3(0f, sign, 0f);
        return new Vector3(0f, 0f, sign);
    }

    private static float MeasureEndCrossSpan(List<Vector3> pts, int sliceAxis, float rMin, float rMax, int o1, int o2)
    {
        float s1 = MeasureSliceAxisSpan(pts, sliceAxis, rMin, rMax, o1, out _, out _);
        float s2 = MeasureSliceAxisSpan(pts, sliceAxis, rMin, rMax, o2, out _, out _);
        return Mathf.Sqrt(s1 * s1 + s2 * s2);
    }

    private static float MeasureSliceAxisSpan(
        List<Vector3> pts,
        int sliceAxis,
        float rMin,
        float rMax,
        int measureAxis,
        out float outMin,
        out float outMax,
        int restrictOther = -1,
        float otherMin = 0f,
        float otherMax = 0f)
    {
        outMin = 0f;
        outMax = 0f;
        bool found = false;
        for (int i = 0; i < pts.Count; i++)
        {
            float sv = pts[i][sliceAxis];
            if (sv < rMin || sv > rMax) continue;
            if (restrictOther >= 0)
            {
                float ov = pts[i][restrictOther];
                if (ov < otherMin || ov > otherMax) continue;
            }
            float mv = pts[i][measureAxis];
            if (!found)
            {
                outMin = mv;
                outMax = mv;
                found = true;
            }
            else
            {
                if (mv < outMin) outMin = mv;
                if (mv > outMax) outMax = mv;
            }
        }
        return found ? Mathf.Max(0f, outMax - outMin) : 0f;
    }

    // =========================================================================
    // PUBLIC ENTRY POINTS (WIRED TO INTERACTABLE OBJECTS)
    // =========================================================================

    public void FocusOnTV()
    {
        if (!CanEnterToolFocus(HeldTool.Remote)) return;
        PickUpRemote();
    }

    public void PickUpRemote()
    {
        if (!CanEnterToolFocus(HeldTool.Remote)) return;
        EnterToolFocus(HeldTool.Remote);
        if (TutorialManager.IsTutorialActive && TutorialManager.Instance != null)
        {
            TutorialManager.Instance.NotifyRemotePickedUp();
        }
    }

    public void PickUpTowel()
    {
        if (!CanEnterToolFocus(HeldTool.Towel)) return;
        EnterToolFocus(HeldTool.Towel);
    }

    public void PickUpHammer()
    {
        if (!CanEnterToolFocus(HeldTool.Hammer)) return;
        EnterToolFocus(HeldTool.Hammer);
    }

    private static bool CanEnterToolFocus(HeldTool tool)
    {
        if (PauseManager.IsGamePaused || GridCrawlerController.InputFrozen || WorldSpaceUpgradeMenu.IsFullscreenShopOpen)
            return false;

        if (TutorialManager.IsTutorialActive && TutorialManager.Instance != null &&
            !TutorialManager.Instance.CanUseToolInTutorial(tool))
        {
            return false;
        }

        return true;
    }

    public void PutDownCurrentTool()
    {
        if (CurrentTool == HeldTool.None) return;

        bool wasRemote = (CurrentTool == HeldTool.Remote);
        ReleaseGrabbedLogoIfAny();
        PlaySound(putDownSound);

        if (hammerSwingCoroutine != null)
        {
            StopCoroutine(hammerSwingCoroutine);
            hammerSwingCoroutine = null;
        }
        isHammerSwinging = false;
        hammerSwingPitchAdd = 0f;
        hammerSwingOffsetAdd = Vector3.zero;

        // Restore desk visual of whichever tool was held (Remote stays on desk as Remote Upgrades station)
        if (CurrentTool == HeldTool.Towel)
        {
            SetDeskTowelVisible(true);
        }
        else if (CurrentTool == HeldTool.Hammer)
        {
            SetDeskHammerVisible(true);
        }

        CurrentTool = HeldTool.None;
        isCursorOnScreen = false;
        prevWipeUV = new Vector2(-1f, -1f);
        smoothedTowelScrubVel = Vector2.zero;

        SetScreenReticleVisible(false);
        SetHoverTowelVisible(false);
        SetHoverHammerVisible(false);

        if (tvScreenCollider != null)
        {
            tvScreenCollider.enabled = false;
        }

        if (!lockCameraInPlace && smoothCamera != null && smoothCamera.enabled)
        {
            smoothCamera.ExitFocusMode(0.28f);
        }

        if (playerController != null)
        {
            playerController.SetTVFocusMode(false);
            playerController.SuppressInteractionsFor(0.30f);
        }

        if (wasRemote && TutorialManager.IsTutorialActive && TutorialManager.Instance != null)
        {
            TutorialManager.Instance.NotifyRemotePutDown();
        }
    }

    private void EnterToolFocus(HeldTool tool)
    {
        if (PauseManager.IsGamePaused) return;
        AutoResolveReferences();

        if (WorldSpaceUpgradeMenu.ActiveMenu != null && WorldSpaceUpgradeMenu.ActiveMenu.IsMenuOpen)
        {
            WorldSpaceUpgradeMenu.ActiveMenu.CloseMenu();
        }

        if (CurrentTool != HeldTool.None && CurrentTool != tool)
        {
            PutDownCurrentTool();
        }

        CurrentTool = tool;
        prevWipeUV = new Vector2(-1f, -1f);
        smoothedTowelScrubVel = Vector2.zero;
        isHammerSwinging = false;
        hammerSwingPitchAdd = 0f;
        hammerSwingOffsetAdd = Vector3.zero;
        PlaySound(pickUpSound);

        if (tool == HeldTool.Remote)
        {
            SetHoverTowelVisible(false);
            SetHoverHammerVisible(false);
            UpdateReticleStyle(remoteReticleOrthoSize, remoteReticleColor);
        }
        else if (tool == HeldTool.Towel)
        {
            SetDeskTowelVisible(false);
            SetScreenReticleVisible(false);
            SetHoverHammerVisible(false);
            EnsureHoverTowelModel();
        }
        else if (tool == HeldTool.Hammer)
        {
            SetDeskHammerVisible(false);
            SetScreenReticleVisible(false);
            SetHoverTowelVisible(false);
            EnsureHoverHammerModel();
        }

        if (tvScreenCollider != null)
        {
            tvScreenCollider.enabled = (tool != HeldTool.Hammer);
        }

        // Lock player movement and rotation via GridCrawlerController
        if (playerController != null)
        {
            playerController.SetTVFocusMode(true);
        }

        // Smoothly zoom camera onto the TV
        if (!lockCameraInPlace && smoothCamera != null && smoothCamera.enabled && tvScreenRenderer != null)
        {
            Bounds b = tvScreenRenderer.bounds;
            Vector3 screenCenter = b.center;

            if (tool == HeldTool.Hammer)
            {
                Bounds tvBody = GetTVBodyBounds();
                float dist = Mathf.Max(1.0f, focusDistanceFromScreen) + 0.34f;
                Vector3 aimPoint = new Vector3(screenCenter.x, Mathf.Lerp(screenCenter.y, tvBody.max.y, 0.50f), screenCenter.z);
                Vector3 focusCamPos = aimPoint + new Vector3(0f, 0.14f, -dist);
                Quaternion focusCamRot = Quaternion.LookRotation((aimPoint - focusCamPos).normalized, Vector3.up);

                float desiredVisibleHeight = (tvBody.size.y * 1.54f) / 0.80f;
                float calculatedFOV = 2f * Mathf.Atan(desiredVisibleHeight / (2f * dist)) * Mathf.Rad2Deg;
                calculatedFOV = Mathf.Clamp(calculatedFOV, 28f, 64f);

                smoothCamera.EnterFocusMode(focusCamPos, focusCamRot, calculatedFOV);
            }
            else
            {
                float dist = Mathf.Max(0.8f, focusDistanceFromScreen);
                Vector3 focusCamPos = screenCenter + new Vector3(0f, 0f, -dist);
                Quaternion focusCamRot = Quaternion.LookRotation((screenCenter - focusCamPos).normalized, Vector3.up);

                float activeViewportFraction = 0.80f;
                float desiredVisibleHeightAtScreen = b.size.y / (targetViewportFill * activeViewportFraction);
                float calculatedFOV = 2f * Mathf.Atan(desiredVisibleHeightAtScreen / (2f * dist)) * Mathf.Rad2Deg;
                calculatedFOV = Mathf.Clamp(calculatedFOV, 22f, 58f);

                smoothCamera.EnterFocusMode(focusCamPos, focusCamRot, calculatedFOV);
            }
        }
    }

    private void UpdateReticleStyle(float orthoDiameter, Color c)
    {
        EnsureScreenReticle();
        if (screenReticleTransform != null)
        {
            screenReticleTransform.localScale = Vector3.one * orthoDiameter;
        }
        if (screenReticleRenderer != null && screenReticleRenderer.material != null)
        {
            Material m = screenReticleRenderer.material;
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * 1.4f);
        }
    }

    private void SetDeskRemoteVisible(bool visible)
    {
        if (remoteInteractable != null)
        {
            remoteInteractable.gameObject.SetActive(visible);
        }
    }

    private void SetDeskTowelVisible(bool visible)
    {
        if (towelInteractable != null)
        {
            towelInteractable.gameObject.SetActive(visible);
        }
    }

    private void SetDeskHammerVisible(bool visible)
    {
        if (hammerInteractable != null)
        {
            hammerInteractable.gameObject.SetActive(visible);
        }
    }

    public void HideScreenReticle()
    {
        SetScreenReticleVisible(false);
        SetHoverTowelVisible(false);
        SetHoverHammerVisible(false);
    }

    private void SetScreenReticleVisible(bool visible)
    {
        if (screenReticleTransform != null && screenReticleTransform.gameObject.activeSelf != visible)
        {
            screenReticleTransform.gameObject.SetActive(visible);
        }
    }

    private void SetHoverTowelVisible(bool visible)
    {
        if (towelHoverTransform != null && towelHoverTransform.gameObject.activeSelf != visible)
        {
            towelHoverTransform.gameObject.SetActive(visible);
        }
    }

    private void SetHoverHammerVisible(bool visible)
    {
        if (hammerHoverTransform != null && hammerHoverTransform.gameObject.activeSelf != visible)
        {
            hammerHoverTransform.gameObject.SetActive(visible);
        }
    }

    // =========================================================================
    // FOCUS CURSOR & SCREEN INTERACTION (CALLED BY GRIDCRAWLERCONTROLLER)
    // =========================================================================

    private bool isHoldingMinigameScreenInput = false;

    public void HandleFocusCursorAndInput(Camera cam)
    {
        if (!IsInFocusMode || cam == null) return;

        if (PauseManager.IsGamePaused)
        {
            SetScreenReticleVisible(false);
            SetHoverTowelVisible(false);
            SetHoverHammerVisible(false);
            isHoldingMinigameScreenInput = false;
            return;
        }

        Vector2 cursorPos = playerController != null
            ? playerController.virtualMousePos
            : (Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));

        Ray ray = cam.ScreenPointToRay(cursorPos);
        bool leftHeld = Mouse.current != null && Mouse.current.leftButton.isPressed;
        bool rightHeld = Mouse.current != null && Mouse.current.rightButton.isPressed;
        bool leftClickedThisFrame = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        if (CurrentTool == HeldTool.Hammer)
        {
            HandleHammerFocusInput(ray, leftClickedThisFrame);
            return;
        }

        // If the player is currently holding/shaking a grabbed DVD logo, lock the cursor inside the TV screen!
        if (grabbedLogo != null)
        {
            if (!leftHeld || CurrentTool != HeldTool.Remote || DVDLogoBouncer.GlobalStaticHalt)
            {
                ReleaseGrabbedLogoIfAny();
            }
            else
            {
                UpdateLockedScreenGrab(ray);
                return;
            }
        }

        bool isMinigameRemote = CurrentTool == HeldTool.Remote && upgradeManager != null && upgradeManager.IsCurrentRemoteMinigame;
        if (!leftHeld && !rightHeld)
        {
            isHoldingMinigameScreenInput = false;
        }

        bool hitScreen = false;
        RaycastHit screenHit = default;

        if (tvScreenCollider != null)
        {
            hitScreen = tvScreenCollider.Raycast(ray, out screenHit, 10f);
        }

        if (hitScreen && isMinigameRemote && (leftHeld || rightHeld))
        {
            isHoldingMinigameScreenInput = true;
        }

        // Keep cursor locked onto the TV screen plane while actively dragging/holding in a minigame (e.g. slingshot drag, swipe, gas/brake)
        if (!hitScreen && isHoldingMinigameScreenInput && isMinigameRemote)
        {
            hitScreen = true;
            screenHit.point = ProjectRayOntoScreenPlane(ray);
            screenHit.normal = -Vector3.forward;
        }

        isCursorOnScreen = hitScreen;

        if (isCursorOnScreen)
        {
            // INSIDE TV SCREEN:
            // Hide 2D UI crosshair
            if (playerController != null)
            {
                playerController.SetFocusCursorVisuals(false, false, "");
            }

            Vector2 uv = ComputeScreenUV(screenHit.point);

            if (CurrentTool == HeldTool.Remote)
            {
                // REMOTE: Show 3D sphere cursor INSIDE the TV RenderTexture (DVDSetup/Camera)
                SetHoverTowelVisible(false);

                Vector3 orthoPoint = ScreenUVToOrthoWorldPoint(uv);
                EnsureScreenReticle();
                SetScreenReticleVisible(true);
                UpdateScreenReticleVisuals();
                if (screenReticleTransform != null)
                {
                    float reticleZ = bouncer != null ? (bouncer.transform.position.z - 0.2f) : (orthoPoint.z - 0.2f);
                    screenReticleTransform.position = new Vector3(orthoPoint.x, orthoPoint.y, reticleZ);
                }

                EnsureMinigameController();
                if (TVMinigameController.Instance != null)
                {
                    TVMinigameController.Instance.OnScreenCursorMoved(orthoPoint);
                }

                HandleRemoteScreenInput(screenHit, uv, orthoPoint, leftClickedThisFrame);
            }
            else if (CurrentTool == HeldTool.Towel)
            {
                // TOWEL: Do NOT show in-screen sphere; hover the actual 3D towel model OUTSIDE on the TV glass!
                SetScreenReticleVisible(false);
                UpdateHoverTowelOnScreen(screenHit, leftHeld);
                HandleTowelScreenInput(uv, leftHeld);
            }
        }
        else
        {
            // OUTSIDE TV SCREEN:
            // Hide 3D screen reticle and 3D hovering towel, show standard 2D reticle + "[Click] Put Down Remote/Towel"
            SetScreenReticleVisible(false);
            SetHoverTowelVisible(false);
            prevWipeUV = new Vector2(-1f, -1f);

            // GRACE ZONE: a border 5% bigger than the screen where nothing happens at all
            // (no screen click, but the tool is NOT put down either).
            if (IsInScreenGraceZone(ray))
            {
                if (playerController != null)
                {
                    playerController.SetFocusCursorVisuals(true, false, "");
                }
                return;
            }

            if (playerController != null)
            {
                string prompt = CurrentTool == HeldTool.Remote ? putDownRemoteText : putDownTowelText;
                playerController.SetFocusCursorVisuals(true, true, prompt);
            }

            if (leftClickedThisFrame)
            {
                PutDownCurrentTool();
            }
        }
    }

    /// <summary>True if the ray hits the screen plane inside the screen rect enlarged by 5% (but not on the screen itself).</summary>
    private bool IsInScreenGraceZone(Ray ray)
    {
        if (tvScreenRenderer == null) return false;
        Bounds b = tvScreenRenderer.bounds;
        Plane screenPlane = new Plane(-Vector3.forward, b.center);
        if (!screenPlane.Raycast(ray, out float enter) || enter <= 0f) return false;
        Vector3 p = ray.GetPoint(enter);
        float padX = b.size.x * 0.05f;
        float padY = b.size.y * 0.05f;
        return p.x >= b.min.x - padX && p.x <= b.max.x + padX &&
               p.y >= b.min.y - padY && p.y <= b.max.y + padY;
    }

    /// <summary>
    /// Updates the 3D Towel model hovering directly over the TV screen glass in room world space,
    /// pressing slightly into the glass when holding left-click and tilting dynamically as the player scrubs.
    /// </summary>
    private void UpdateHoverTowelOnScreen(RaycastHit screenHit, bool isWiping)
    {
        EnsureHoverTowelModel();
        if (towelHoverTransform == null) return;

        bool wasInactive = !towelHoverTransform.gameObject.activeSelf;
        SetHoverTowelVisible(true);

        // Determine outward normal toward the player camera (-Z in room space)
        Vector3 outwardNormal = screenHit.normal;
        Transform camTr = smoothCamera != null ? smoothCamera.transform : (Camera.main != null ? Camera.main.transform : null);
        if (camTr != null)
        {
            Vector3 toCam = (camTr.position - screenHit.point).normalized;
            if (Vector3.Dot(outwardNormal, toCam) < 0f)
            {
                outwardNormal = -outwardNormal;
            }
        }

        float depthOffset = towelHoverSurfaceOffset + (isWiping ? towelPressDepthOffset : 0f);
        Vector3 targetWorldPos = screenHit.point + outwardNormal * depthOffset;

        float dt = Mathf.Max(0.0001f, Time.deltaTime);
        if (wasInactive)
        {
            towelHoverTransform.position = targetWorldPos;
            lastTowelWorldPos = targetWorldPos;
            smoothedTowelScrubVel = Vector2.zero;
        }
        else
        {
            towelHoverTransform.position = Vector3.Lerp(
                towelHoverTransform.position,
                targetWorldPos,
                Mathf.Clamp01(dt * towelHoverFollowSpeed));

            Vector3 worldDelta = (towelHoverTransform.position - lastTowelWorldPos) / dt;
            lastTowelWorldPos = towelHoverTransform.position;
            Vector2 targetVel = new Vector2(worldDelta.x, worldDelta.y);
            smoothedTowelScrubVel = Vector2.Lerp(smoothedTowelScrubVel, targetVel, Mathf.Clamp01(dt * 16f));
        }

        towelHoverTransform.localScale = towelHoverScale;

        // Base rotation aligns the towel flush with the TV screen surface + user's rotation offset
        Quaternion surfaceBasis = Quaternion.LookRotation(-outwardNormal, Vector3.up);
        float tiltZ = Mathf.Clamp(-smoothedTowelScrubVel.x * towelScrubTiltAmount, -28f, 28f);
        float tiltX = Mathf.Clamp(smoothedTowelScrubVel.y * (towelScrubTiltAmount * 0.65f), -20f, 20f);
        Quaternion scrubTilt = Quaternion.Euler(tiltX, 0f, tiltZ);

        towelHoverTransform.rotation = surfaceBasis * scrubTilt * Quaternion.Euler(towelHoverRotationOffset);
    }

    private void HandleHammerFocusInput(Ray ray, bool leftClickedThisFrame)
    {
        SetScreenReticleVisible(false);
        SetHoverTowelVisible(false);
        EnsureHoverHammerModel();

        Bounds tvBody = GetTVBodyBounds();
        Plane strikePlane = new Plane(-Vector3.forward, new Vector3(tvBody.center.x, tvBody.center.y, tvBody.center.z - 0.03f));
        bool hitPlane = strikePlane.Raycast(ray, out float enter) && enter > 0f;
        Vector3 p = hitPlane ? ray.GetPoint(enter) : tvBody.center;

        bool inStrikeZone = isHammerSwinging || (hitPlane &&
            p.x >= tvBody.min.x - 0.12f && p.x <= tvBody.max.x + 0.12f &&
            p.y >= tvBody.min.y - 0.06f && p.y <= tvBody.max.y + 0.42f);

        bool inGraceZone = !inStrikeZone && hitPlane &&
            p.x >= tvBody.min.x - 0.20f && p.x <= tvBody.max.x + 0.20f &&
            p.y >= tvBody.min.y - 0.12f && p.y <= tvBody.max.y + 0.50f;

        if (inStrikeZone)
        {
            if (playerController != null)
            {
                playerController.SetFocusCursorVisuals(false, false, "");
            }

            if (hammerHoverTransform != null)
            {
                bool wasInactive = !hammerHoverTransform.gameObject.activeSelf;
                SetHoverHammerVisible(true);

                float effectiveHoverHeight = Mathf.Max(hammerHoverHeightAboveTV, 0.28f);
                float targetX = Mathf.Clamp(p.x, tvBody.min.x + 0.06f, tvBody.max.x - 0.06f);
                float idleBob = isHammerSwinging ? 0f : Mathf.Sin(Time.time * 3.1f) * 0.008f;
                Vector3 basePos = new Vector3(targetX, tvBody.max.y + effectiveHoverHeight + idleBob, tvBody.center.z - 0.04f);
                Vector3 targetPos = basePos + hammerSwingOffsetAdd;

                if (wasInactive)
                {
                    hammerHoverTransform.position = targetPos;
                }
                else
                {
                    float followRate = isHammerSwinging ? 48f : hammerHoverFollowSpeed;
                    hammerHoverTransform.position = Vector3.Lerp(
                        hammerHoverTransform.position,
                        targetPos,
                        Mathf.Clamp01(Time.deltaTime * followRate));
                }

                hammerHoverTransform.localScale = hammerHoverScale;
                hammerHoverTransform.rotation = Quaternion.Euler(hammerHoverRotationOffset) * Quaternion.Euler(0f, -22f, 0f);

                if (hammerSwingPivot != null)
                {
                    hammerSwingPivot.localRotation = Quaternion.Euler(hammerSwingPitchAdd, 0f, 0f);
                }
            }

            if (leftClickedThisFrame && !isHammerSwinging)
            {
                if (hammerSwingCoroutine != null) StopCoroutine(hammerSwingCoroutine);
                hammerSwingCoroutine = StartCoroutine(PlayHammerSwingRoutine());
            }
        }
        else
        {
            SetHoverHammerVisible(false);

            if (inGraceZone)
            {
                if (playerController != null)
                {
                    playerController.SetFocusCursorVisuals(true, false, "");
                }
                return;
            }

            if (playerController != null)
            {
                playerController.SetFocusCursorVisuals(true, true, putDownHammerText);
            }

            if (leftClickedThisFrame)
            {
                PutDownCurrentTool();
            }
        }
    }

    private System.Collections.IEnumerator PlayHammerSwingRoutine()
    {
        isHammerSwinging = true;

        // 1. Crisp wind-up lift & cock back
        const float windupDur = 0.075f;
        float t = 0f;
        while (t < windupDur)
        {
            t += Time.deltaTime;
            float n = Mathf.Clamp01(t / windupDur);
            float ease = n * (2f - n);
            hammerSwingPitchAdd = Mathf.Lerp(0f, -38f, ease);
            hammerSwingOffsetAdd = Vector3.Lerp(Vector3.zero, new Vector3(0f, 0.07f, -0.04f), ease);
            yield return null;
        }

        // 2. Fast accelerated downward strike onto top of Televisor_80
        const float strikeDur = 0.055f;
        float effectiveHoverHeight = Mathf.Max(hammerHoverHeightAboveTV, 0.28f);
        float dropDepth = -(effectiveHoverHeight - 0.05f);
        t = 0f;
        while (t < strikeDur)
        {
            t += Time.deltaTime;
            float n = Mathf.Clamp01(t / strikeDur);
            float easeIn = n * n * n;
            hammerSwingPitchAdd = Mathf.Lerp(-38f, 46f, easeIn);
            hammerSwingOffsetAdd = Vector3.Lerp(new Vector3(0f, 0.07f, -0.04f), new Vector3(0f, dropDepth, 0.02f), easeIn);
            yield return null;
        }

        // 3. Impact: jiggle TV, clear static or slam top-1/5th DVD logos downward
        if (TVScreenHazard.Instance != null)
        {
            TVScreenHazard.Instance.SlapTV();
        }

        // 4. Springy bounce recovery back to idle hover pose
        const float recoverDur = 0.17f;
        t = 0f;
        while (t < recoverDur)
        {
            t += Time.deltaTime;
            float n = Mathf.Clamp01(t / recoverDur);
            float smooth = n * n * (3f - 2f * n);
            float rebound = Mathf.Sin(n * Mathf.PI) * -10f * (1f - n);
            hammerSwingPitchAdd = Mathf.Lerp(46f, 0f, smooth) + rebound;
            hammerSwingOffsetAdd = Vector3.Lerp(new Vector3(0f, dropDepth, 0.02f), Vector3.zero, smooth);
            yield return null;
        }

        hammerSwingPitchAdd = 0f;
        hammerSwingOffsetAdd = Vector3.zero;
        isHammerSwinging = false;
        hammerSwingCoroutine = null;
    }

    /// <summary>
    /// While holding a logo with the Grab & Shake Remote, projects the mouse ray onto the TV screen plane
    /// and clamps the UV so the cursor and logo can NEVER leave the TV screen until the click hold is released.
    /// </summary>
    private void UpdateLockedScreenGrab(Ray ray)
    {
        isCursorOnScreen = true;

        if (playerController != null)
        {
            playerController.SetFocusCursorVisuals(false, false, "");
        }

        Vector3 worldPointOnScreenPlane = ProjectRayOntoScreenPlane(ray);
        Vector2 clampedUV = ComputeScreenUV(worldPointOnScreenPlane);
        clampedUV.x = Mathf.Clamp(clampedUV.x, 0.02f, 0.98f);
        clampedUV.y = Mathf.Clamp(clampedUV.y, 0.02f, 0.98f);

        Vector3 orthoPoint = ScreenUVToOrthoWorldPoint(clampedUV);

        EnsureScreenReticle();
        SetScreenReticleVisible(true);
        if (screenReticleTransform != null)
        {
            float reticleZ = bouncer != null ? (bouncer.transform.position.z - 0.2f) : (orthoPoint.z - 0.2f);
            screenReticleTransform.position = new Vector3(orthoPoint.x, orthoPoint.y, reticleZ);
        }

        Vector3 targetLogoCenter = new Vector3(
            orthoPoint.x + grabCenterOffset.x,
            orthoPoint.y + grabCenterOffset.y,
            orthoPoint.z);

        grabbedLogo.UpdateGrabbedPosition(targetLogoCenter, Time.deltaTime);
    }

    private void ReleaseGrabbedLogoIfAny()
    {
        if (grabbedLogo != null)
        {
            grabbedLogo.EndGrab();
            grabbedLogo = null;
            if (grabReleaseSound != null)
            {
                PlaySound(grabReleaseSound);
            }
        }
    }

    private Vector3 ProjectRayOntoScreenPlane(Ray ray)
    {
        if (tvScreenRenderer == null) return ray.GetPoint(focusDistanceFromScreen);
        Bounds b = tvScreenRenderer.bounds;
        Plane screenPlane = new Plane(-Vector3.forward, b.center);
        if (screenPlane.Raycast(ray, out float enter) && enter > 0f)
        {
            return ray.GetPoint(enter);
        }
        return b.center;
    }

    private void HandleRemoteScreenInput(RaycastHit screenHit, Vector2 uv, Vector3 orthoPoint, bool leftClickedThisFrame)
    {
        if (!leftClickedThisFrame) return;
        if (bouncer == null || bouncer.RenderCamera == null) return;
        if (DVDLogoBouncer.GlobalStaticHalt) return;

        // If an active Remote Minigame (Dino Jump Remote or Pong Paddle Remote) is running, let it handle the screen click
        if (TVMinigameController.Instance != null && TVMinigameController.Instance.OnScreenClicked(orthoPoint))
        {
            return;
        }

        int activeRemoteTier = upgradeManager != null ? upgradeManager.ActiveRemoteTier : 0;
        // Remote Tiers:
        // 0 = Tier 1: Stock Clicker (Direct Hit Impulse)
        // 1 = Tier 2: Mitosis Splitter (Direct Hit + Split into 2x Children + Recombine)
        // 2 = Tier 3: Telekinetic Grabber (Click & Hold Logo to Grab & Drag into Walls/Corners)
        // 3 = Tier 4: Pinball Bumper Pro (Direct Hit on Logo + Click Empty Screen to Spawn up to 5 Bumpers)
        // 4 = Tier 5: Dino Jump Remote (No-Internet Dino & Bird Jumper while holding remote)
        // 5 = Tier 6: Pong Paddle Remote (1-Sided Pong Bar Defender while holding remote)
        // 6 = Tier 7: Suika Merger Remote (Suika Logo Drop & Exponential Merger while holding remote)
        // 7 = Tier 8: Tower Stack Remote (Deformed Logo Tower Stacker while holding remote)
        // 8 = Tier 9: Fish Frenzy Remote (Eat Smaller Swimming DVD Logos while holding remote)
        // 9 = Tier 10: Block Blast Remote (Full-screen 8x8 DVD Block Blast Grid while holding remote)
        // 10 = Tier 11: Omni-Remote 9000 (Ultimate Remote: Direct Hit + Mitosis Split + Pinball Bumpers!)

        bool isOmni = upgradeManager != null ? upgradeManager.IsCurrentRemoteOmni : (activeRemoteTier == 13);
        bool isGrabShakeRemote = (activeRemoteTier == 2) || (isOmni && ultimateIncludesGrabShake);
        bool canMitosisSplit = (activeRemoteTier == 1) || isOmni;
        bool canSpawnBumpers = (activeRemoteTier == 3) || isOmni;

        // Check if any active DVD logo (main or split child) is under the reticle
        DVDLogoBouncer hitLogo = FindLogoAtOrthoPoint(orthoPoint);

        if (hitLogo != null)
        {
            if (isGrabShakeRemote)
            {
                grabbedLogo = hitLogo;
                Vector3 logoCenter = hitLogo.GetLogoCenter();
                grabCenterOffset = new Vector2(logoCenter.x - orthoPoint.x, logoCenter.y - orthoPoint.y);
                grabbedLogo.BeginGrab();
                PlaySound(grabStartSound != null ? grabStartSound : (bouncer.directHitSound != null ? bouncer.directHitSound : pickUpSound));
            }
            else
            {
                hitLogo.ApplyDirectHit(orthoPoint, screenHit.point, canMitosisSplit);
            }
        }
        else if (canSpawnBumpers)
        {
            // Pinball Bumpers Remote / Ultimate Remote: Clicking empty screen space spawns a 3D bumper inside the TV screen
            AudioSource sharedAudio = bouncer.audioSource != null ? bouncer.audioSource : focusAudioSource;
            Vector3 bumperOrthoPos = new Vector3(orthoPoint.x, orthoPoint.y, bouncer.transform.position.z - 0.1f);
            ScreenBumper.SpawnBumper(
                screenHit.point,
                screenHit.normal,
                bumperOrthoPos,
                bouncer.RenderCamera,
                bouncer.gameObject.layer,
                sharedAudio,
                bumperSpawnSound,
                bumperPingSound,
                bumperOrthoRadius,
                maxActiveBumpers,
                customBumperPrefab,
                bumperColor);
        }
    }

    private void HandleTowelScreenInput(Vector2 uv, bool leftHeld)
    {
        if (screenCleaner == null) return;

        if (leftHeld)
        {
            if (prevWipeUV.x < 0f)
            {
                screenCleaner.WipeStrokeUV(uv, uv);
            }
            else
            {
                screenCleaner.WipeStrokeUV(prevWipeUV, uv);
            }
            prevWipeUV = uv;
        }
        else
        {
            prevWipeUV = new Vector2(-1f, -1f);
        }
    }

    /// <summary>
    /// Converts a world-space point on the TV screen mesh into normalized (0..1, 0..1) screen UV coordinates.
    /// Uses the screen renderer's world-space AABB for distortion-free mapping across the flat CRT screen face.
    /// </summary>
    public Vector2 ComputeScreenUV(Vector3 worldHitPoint)
    {
        if (tvScreenRenderer == null) return new Vector2(0.5f, 0.5f);

        Bounds b = tvScreenRenderer.bounds;
        float width = Mathf.Max(0.001f, b.size.x);
        float height = Mathf.Max(0.001f, b.size.y);

        // From the player's viewpoint (looking towards +Z at the screen), left is min.x and right is max.x
        float u = Mathf.Clamp01((worldHitPoint.x - b.min.x) / width);
        float v = Mathf.Clamp01((worldHitPoint.y - b.min.y) / height);

        return new Vector2(u, v);
    }

    /// <summary>
    /// Maps a normalized (0..1) screen UV coordinate into the orthographic camera's world space where DVDLogoBouncer lives.
    /// </summary>
    public Vector3 ScreenUVToOrthoWorldPoint(Vector2 uv)
    {
        if (bouncer == null || bouncer.RenderCamera == null) return Vector3.zero;

        Camera orthoCam = bouncer.RenderCamera;
        Vector3 camPos = orthoCam.transform.position;
        float halfH = orthoCam.orthographicSize;
        float halfW = halfH * orthoCam.aspect;

        float orthoX = Mathf.Lerp(camPos.x - halfW, camPos.x + halfW, uv.x);
        float orthoY = Mathf.Lerp(camPos.y - halfH, camPos.y + halfH, uv.y);

        return new Vector3(orthoX, orthoY, bouncer.transform.position.z);
    }

    private DVDLogoBouncer FindLogoAtOrthoPoint(Vector3 orthoPoint)
    {
        DVDLogoBouncer bestMatch = null;
        float bestDistSq = float.MaxValue;

        var logos = DVDLogoBouncer.ActiveLogos;
        for (int i = 0; i < logos.Count; i++)
        {
            DVDLogoBouncer logo = logos[i];
            if (logo == null || !logo.isActiveAndEnabled) continue;

            Vector3 center = logo.GetLogoCenter();
            float halfW = logo.HalfWidth + logoHitboxPadding;
            float halfH = logo.HalfHeight + logoHitboxPadding;

            float dx = Mathf.Abs(orthoPoint.x - center.x);
            float dy = Mathf.Abs(orthoPoint.y - center.y);

            if (dx <= halfW && dy <= halfH)
            {
                float dSq = dx * dx + dy * dy;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestMatch = logo;
                }
            }
        }

        return bestMatch;
    }

    private void PlaySound(AudioClip clip)
    {
        if (clip == null) return;
        if (focusAudioSource != null)
        {
            focusAudioSource.PlayOneShot(clip, 0.85f);
        }
        else if (bouncer != null && bouncer.audioSource != null)
        {
            bouncer.audioSource.PlayOneShot(clip, 0.85f);
        }
    }
}
